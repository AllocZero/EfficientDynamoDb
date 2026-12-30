using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.Internal.Constants;

namespace EfficientDynamoDb.Internal
{
    internal static class HttpResponseExtensions
    {
        internal static bool IsGzipEncoded(this HttpResponseMessage response)
        {
            if (!response.Content.Headers.NonValidated.TryGetValues(HeaderKeys.ContentEncodingHeader, out var values))
                return false;

            foreach (var value in values)
            {
                if (value.Equals("gzip", StringComparison.OrdinalIgnoreCase) ||
                    value.Contains("gzip", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Returns a decoding stream for a successful response.
        /// Trusts the Content-Encoding header (DynamoDB is honest for 2xx responses).
        /// The returned stream owns the underlying stream when gzip is used.
        /// </summary>
        internal static async ValueTask<Stream> GetDecodedStreamAsync(this HttpResponseMessage response, CancellationToken cancellationToken = default)
        {
            var rawStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return !response.IsGzipEncoded()
                ? rawStream
                : new GZipStream(rawStream, CompressionMode.Decompress, leaveOpen: false);
        }
    }
}
