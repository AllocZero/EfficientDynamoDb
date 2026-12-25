using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Internal.Reader;

namespace EfficientDynamoDb.Internal.Extensions
{
    internal static class HttpResponseMessageExtensions
    {
        internal static async ValueTask<Document?> ReadDocumentAsync(this HttpResponseMessage response, IParsingOptions options, CancellationToken cancellationToken = default)
        {
            await using var responseStream = await response.GetDecodedStreamAsync(cancellationToken).ConfigureAwait(false);

            var expectedCrc = response.GetExpectedCrc();
            var bufferSize = DdbJsonReader.DefaultBufferSize;
            var contentLength = response.Content.Headers.ContentLength;
            if (contentLength.HasValue && contentLength.Value > bufferSize && contentLength.Value < 256 * 1024 && !response.IsGzipEncoded())
                bufferSize = (int) contentLength.Value + 1;

            var result = await DdbJsonReader.ReadAsync(responseStream, options, expectedCrc.HasValue, cancellationToken, bufferSize).ConfigureAwait(false);

            if (expectedCrc.HasValue && expectedCrc.Value != result.Crc)
                throw new ChecksumMismatchException();

            return result.Value;
        }

        internal static uint? GetExpectedCrc(this HttpResponseMessage response)
        {
            // Unable to verify crc for gzipped content because DDB provides expected crc for the compressed data instead of decompressed.
            // Validating it would require an additional pass over the compressed data to calculate crc.
            if (response.IsGzipEncoded())
                return null;

            if (!response.Content.Headers.ContentLength.HasValue)
                return null;

            if (response.Headers.NonValidated.TryGetValues("x-amz-crc32", out var crcHeaderValues))
            {
                foreach (var val in crcHeaderValues)
                {
                    if (uint.TryParse(val, out var expectedCrc))
                        return expectedCrc;
                    break;
                }
            }

            return null;
        }
    }
}
