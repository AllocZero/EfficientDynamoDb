using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Internal.Converters.Json;
using EfficientDynamoDb.Internal.Core;
using EfficientDynamoDb.Internal.Reader;
using EfficientDynamoDb.Operations.Shared;

namespace EfficientDynamoDb.Internal
{
    internal static class ErrorHandler
    {
        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        };

        public static async Task<DdbException> ProcessErrorAsync(DynamoDbContextMetadata metadata, HttpResponseMessage response, CancellationToken cancellationToken = default)
        {
            try
            {
                await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
                    return new ServiceUnavailableException("DynamoDB is currently unavailable. (This should be a temporary state.)");

                var hasGzipHeader = response.IsGzipEncoded();
                using var parsedStreamOwner = await DecodeErrorStreamAsync(responseStream, hasGzipHeader, cancellationToken).ConfigureAwait(false);

                var errorStream = parsedStreamOwner.Stream;
                var error = await JsonSerializer.DeserializeAsync<Error>(errorStream, SerializerOptions, cancellationToken).ConfigureAwait(false);
                errorStream.Position = 0;

                return response.StatusCode switch
                {
                    HttpStatusCode.BadRequest => await ProcessBadRequestAsync(metadata, errorStream, error, cancellationToken).ConfigureAwait(false),
                    HttpStatusCode.InternalServerError => new InternalServerErrorException(error.Message),
                    _ => new DdbException(error.Message)
                };
            }
            finally
            {
                response.Dispose();
            }
        }

        private static async Task<(byte[] Buffer, int Length)> ReadStreamToPooledBufferAsync(Stream source, CancellationToken ct)
        {
            using var writer = new PooledByteBufferWriter();
            while (true)
            {
                var memory = writer.GetMemory(4096);
                var bytesRead = await source.ReadAsync(memory, ct).ConfigureAwait(false);
                if (bytesRead == 0)
                    break;

                writer.Advance(bytesRead);
            }

            return writer.DetachBuffer();
        }

        private static async Task<DecodedStreamOwner> DecodeErrorStreamAsync(Stream responseStream, bool hasGzipHeader, CancellationToken ct = default)
        {
            var (buffer, length) = await ReadStreamToPooledBufferAsync(responseStream, ct).ConfigureAwait(false);
            try
            {
                // DynamoDB lies: error responses may carry Content-Encoding: gzip but the body is NOT gzipped.
                // When the header claims gzip, detect actual gzip by inspecting magic bytes (0x1F 0x8B).
                if (!hasGzipHeader || length < 2 || buffer[0] != 0x1F || buffer[1] != 0x8B)
                    return new DecodedStreamOwner(buffer, length);

                // Rare path: error response was actually gzip-encoded — decompress eagerly into a pooled buffer.
                using var compressedStream = new MemoryStream(buffer, 0, length, writable: false);
                await using var gz = new GZipStream(compressedStream, CompressionMode.Decompress, leaveOpen: true);
                var (decompressedBuffer, decompressedLength) = await ReadStreamToPooledBufferAsync(gz, ct).ConfigureAwait(false);

                buffer.AsSpan(0, length).Clear();
                ArrayPool<byte>.Shared.Return(buffer);
                buffer = null!;

                return new DecodedStreamOwner(decompressedBuffer, decompressedLength);
            }
            catch (Exception)
            {
                if (buffer != null)
                {
                    buffer.AsSpan(0, length).Clear();
                    ArrayPool<byte>.Shared.Return(buffer);
                }

                throw;
            }
        }

        private static ValueTask<DdbException> ProcessBadRequestAsync(DynamoDbContextMetadata metadata, Stream errorStream, Error error, CancellationToken cancellationToken)
        {
            if (error.Type is null)
                return new(new DdbException(string.Empty));

            var exceptionStart = error.Type.LastIndexOf('#');
            var type = exceptionStart != -1 ? error.Type.AsSpan(exceptionStart + 1) : error.Type.AsSpan();

            if (type.Equals("TransactionCanceledException", StringComparison.Ordinal))
                return ParseTransactionCancelledException();

            if (type.Equals("ConditionalCheckFailedException", StringComparison.Ordinal))
                return ParseConditionalCheckFailedException();

            if (type.Equals("ProvisionedThroughputExceededException", StringComparison.Ordinal))
                return new(new ProvisionedThroughputExceededException(error.Message));
            if (type.Equals("AccessDeniedException", StringComparison.Ordinal))
                return new(new AccessDeniedException(error.Message));
            if (type.Equals("IncompleteSignatureException", StringComparison.Ordinal))
                return new(new IncompleteSignatureException(error.Message));
            if (type.Equals("ItemCollectionSizeLimitExceededException", StringComparison.Ordinal))
                return new(new ItemCollectionSizeLimitExceededException(error.Message));
            if (type.Equals("LimitExceededException", StringComparison.Ordinal))
                return new(new LimitExceededException(error.Message));
            if (type.Equals("MissingAuthenticationTokenException", StringComparison.Ordinal))
                return new(new MissingAuthenticationTokenException(error.Message));
            if (type.Equals("RequestLimitExceeded", StringComparison.Ordinal))
                return new(new RequestLimitExceededException(error.Message));
            if (type.Equals("ResourceInUseException", StringComparison.Ordinal))
                return new(new ResourceInUseException(error.Message));
            if (type.Equals("ResourceNotFoundException", StringComparison.Ordinal))
                return new(new ResourceNotFoundException(error.Message));
            if (type.Equals("ThrottlingException", StringComparison.Ordinal))
                return new(new ThrottlingException(error.Message));
            if (type.Equals("UnrecognizedClientException", StringComparison.Ordinal))
                return new(new UnrecognizedClientException(error.Message));
            if (type.Equals("ValidationException", StringComparison.Ordinal))
                return new(new ValidationException(error.Message));
            if (type.Equals("IdempotentParameterMismatchException", StringComparison.Ordinal))
                return new(new IdempotentParameterMismatchException(error.Message));
            if (type.Equals("TransactionInProgressException", StringComparison.Ordinal))
                return new(new TransactionInProgressException(error.Message));

            return new(new DdbException(error.Message ?? type.ToString()));

            async ValueTask<DdbException> ParseTransactionCancelledException()
            {
                var classInfo = metadata.GetOrAddClassInfo(typeof(TransactionCancelledResponse), typeof(JsonObjectDdbConverter<TransactionCancelledResponse>));
                var transactionCancelledResponse = await EntityDdbJsonReader.ReadAsync<TransactionCancelledResponse>(errorStream, classInfo, metadata,
                        false, cancellationToken: cancellationToken).ConfigureAwait(false);
                return new TransactionCanceledException(transactionCancelledResponse.Value!.CancellationReasons, error.Message);
            }

            async ValueTask<DdbException> ParseConditionalCheckFailedException()
            {
                var classInfo = metadata.GetOrAddClassInfo(typeof(ConditionalCheckFailedResponse),
                    typeof(JsonObjectDdbConverter<ConditionalCheckFailedResponse>));
                var conditionalCheckFailedResponse = await EntityDdbJsonReader.ReadAsync<ConditionalCheckFailedResponse>(errorStream,
                    classInfo, metadata, false, cancellationToken: cancellationToken).ConfigureAwait(false);
                return new ConditionalCheckFailedException(conditionalCheckFailedResponse.Value!.Item, error.Message);
            }
        }

        private readonly struct DecodedStreamOwner : IDisposable
        {
            private readonly byte[] _buffer;
            private readonly int _length;
            public readonly MemoryStream Stream;

            public DecodedStreamOwner(byte[] buffer, int length)
            {
                _buffer = buffer;
                _length = length;
                Stream = new MemoryStream(buffer, 0, length, writable: false, publiclyVisible: true);
            }

            public void Dispose()
            {
                Stream.Dispose();
                _buffer.AsSpan(0, _length).Clear();
                ArrayPool<byte>.Shared.Return(_buffer);
            }
        }

        private readonly struct Error
        {
            [JsonPropertyName("__type")]
            public string? Type { get; }

            [JsonPropertyName("message")]
            public string Message { get; }

            [JsonConstructor]
            public Error(string? type, string message)
            {
                Type = type;
                Message = message;
            }
        }
    }
}
