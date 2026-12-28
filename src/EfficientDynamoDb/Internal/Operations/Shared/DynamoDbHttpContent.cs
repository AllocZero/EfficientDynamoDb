using System;
using System.Buffers;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.Internal.Core;
using Microsoft.IO;

namespace EfficientDynamoDb.Internal.Operations.Shared
{
    internal abstract class DynamoDbHttpContent : HttpContent
    {
        internal static readonly RecyclableMemoryStreamManager MemoryStreamManager = new RecyclableMemoryStreamManager();
        private static readonly JsonWriterOptions JsonWriterOptions = new JsonWriterOptions {SkipValidation = true};

        private MemoryStream? _pooledContentStream;
        private byte[]? _serializedBuffer;
        private int _serializedLength;
        private MemoryStream? _serializedReadStream;

        protected DynamoDbHttpContent(string amzTarget)
        {
            // Skipping validation is safe here because all subclasses pass compile-time constant DynamoDB target names and Content-Type is a constant.
            Headers.TryAddWithoutValidation("X-AMZ-Target", amzTarget);
            Headers.TryAddWithoutValidation("Content-Type", "application/x-amz-json-1.0");
        }

        internal ValueTask<ReadOnlyMemory<byte>> GetSerializedContentAsync()
        {
            if (_serializedBuffer != null)
                return new ValueTask<ReadOnlyMemory<byte>>(_serializedBuffer.AsMemory(0, _serializedLength));

            var bufferWriter = new PooledByteBufferWriter();
            var jsonWriter = new Utf8JsonWriter(bufferWriter, JsonWriterOptions);
            ValueTask writeTask;
            try
            {
                writeTask = WriteDataAsync(new DdbWriter(jsonWriter, bufferWriter));
            }
            catch
            {
                // Dispose the writer first so pending bytes are flushed into bufferWriter and cleared before returning to ArrayPool.
                jsonWriter.Dispose();
                bufferWriter.Dispose();
                throw;
            }

            if (writeTask.IsCompletedSuccessfully)
            {
                try
                {
                    jsonWriter.Dispose();
                    return new ValueTask<ReadOnlyMemory<byte>>(CompleteSerialization(bufferWriter));
                }
                finally
                {
                    bufferWriter.Dispose();
                }
            }

            return FinishGetSerializedContentAsync(bufferWriter, jsonWriter, writeTask);
        }

        private async ValueTask<ReadOnlyMemory<byte>> FinishGetSerializedContentAsync(
            PooledByteBufferWriter bufferWriter, Utf8JsonWriter jsonWriter, ValueTask writeTask)
        {
            using (bufferWriter)
            {
                await using (jsonWriter.ConfigureAwait(false))
                {
                    await writeTask.ConfigureAwait(false);
                }

                return CompleteSerialization(bufferWriter);
            }
        }

        private ReadOnlyMemory<byte> CompleteSerialization(PooledByteBufferWriter bufferWriter)
        {
            (_serializedBuffer, _serializedLength) = bufferWriter.DetachBuffer();
            // Otherwise HttpClient adds this header during the send, which isn't thread-safe when a custom handler sends the same content in parallel
            Headers.ContentLength = _serializedLength;
            return _serializedBuffer.AsMemory(0, _serializedLength);
        }

        protected override Task<Stream> CreateContentReadStreamAsync()
        {
            if (_serializedBuffer != null)
                return Task.FromResult<Stream>(_serializedReadStream = new MemoryStream(_serializedBuffer, 0, _serializedLength, writable: false, publiclyVisible: true));

            return GlobalDynamoDbConfig.UseMemoryStreamPooling ? CreatePooledContentReadStreamAsync() : base.CreateContentReadStreamAsync();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                _pooledContentStream?.Dispose();
                _pooledContentStream = null;

                var buffer = _serializedBuffer;
                if (buffer != null)
                {
                    _serializedBuffer = null;
                    buffer.AsSpan(0, _serializedLength).Clear();
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }
        }

        private async Task<Stream> CreatePooledContentReadStreamAsync()
        {
            if (_pooledContentStream != null)
                return _pooledContentStream;

            _pooledContentStream = new RecyclableMemoryStream(MemoryStreamManager);

            await SerializeToStreamAsync(_pooledContentStream, null).ConfigureAwait(false);

            _pooledContentStream.Position = 0;
            return _pooledContentStream;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            if (_serializedBuffer != null)
            {
                // HttpContent caches the read stream, so rewind it for custom handlers that read the body again on retry
                if (_serializedReadStream is { CanSeek: true })
                    _serializedReadStream.Position = 0;

                return stream.WriteAsync(_serializedBuffer.AsMemory(0, _serializedLength)).AsTask();
            }

            return SerializeToStreamSlowAsync(stream);
        }

        private async Task SerializeToStreamSlowAsync(Stream stream)
        {
            if (_pooledContentStream?.Length > 0)
            {
                try
                {
                    await _pooledContentStream.CopyToAsync(stream).ConfigureAwait(false);
                }
                finally
                {
                    // Newer RecyclableMemoryStream versions move the position even when the copy fails, and retries read the same stream
                    _pooledContentStream.Position = 0;
                }

                return;
            }

            // Pooled buffer may seems redundant while reviewing current method, but when passed to json writer it completely changes the write logic.
            // Instead of reallocating new in-memory arrays when json size grows and Flush is not called explicitly - it now uses pooled buffer.
            // With proper flushing logic amount of buffer growths/copies should be zero and amount of memory allocations should be zero as well.
            using var bufferWriter = new PooledByteBufferWriter(stream);
            await using var writer = new Utf8JsonWriter(bufferWriter, JsonWriterOptions);
            var ddbWriter = new DdbWriter(writer, bufferWriter);

            await WriteDataAsync(ddbWriter).ConfigureAwait(false);

            await ddbWriter.FlushAsync().ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            if (_serializedBuffer != null)
            {
                length = _serializedLength;
                return true;
            }

            if (_pooledContentStream != null)
            {
                length = _pooledContentStream.Length;
                return true;
            }

            length = 0;
            return false;
        }

        /// <summary>
        /// When implementation suspects that amount of bytes written is close to 16KB, it should call <see cref="PooledByteBufferWriter.ShouldFlush"/> and in case of true result - call <see cref="PooledByteBufferWriter.FlushAsync"/>. <br/><br/>
        /// Keep in mind that <see cref="ValueTask"/> calls have a certain overhead, so we only want keep asynchronous writes for request content builders. <br/>
        /// Write implementations of <see cref="IAttributeValue"/> continue to be synchronous and in general are not expected to produce JSON bigger than 16KB.
        /// </summary>
        protected abstract ValueTask WriteDataAsync(DdbWriter writer);
    }
}
