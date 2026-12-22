using System;
using System.Buffers;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Core;
using EfficientDynamoDb.Internal.Signing.Builders;

namespace EfficientDynamoDb.Internal.Signing
{
    internal static class AwsRequestSigner
    {
        private const string InvalidRequestErrorMessage = "Request URI is invalid. It must either be an absolute URI or base address must be set";

        private static ReadOnlySpan<byte> CanonicalUriAndEmptyQueryBytes => "\n/\n\nhost:"u8;
        private static ReadOnlySpan<byte> XAmzDateHeaderPrefixBytes => "\nx-amz-date:"u8;
        private static ReadOnlySpan<byte> XAmzSecurityTokenHeaderPrefixBytes => "\nx-amz-security-token:"u8;
        private static ReadOnlySpan<byte> SignedHeadersNoTokenSuffixBytes => "\n\nhost;x-amz-date\n"u8;
        private static ReadOnlySpan<byte> SignedHeadersWithTokenSuffixBytes => "\n\nhost;x-amz-date;x-amz-security-token\n"u8;
        private static ReadOnlySpan<byte> StringToSignPrefixBytes => "AWS4-HMAC-SHA256\n"u8;
        private static ReadOnlySpan<byte> CredentialScopeSuffixBytes => "/dynamodb/aws4_request\n"u8;

        private const string SignedHeadersNoToken = "host;x-amz-date";
        private const string SignedHeadersWithToken = "host;x-amz-date;x-amz-security-token";

        public static void Sign(HttpRequestMessage request, Stream content, in SigningMetadata metadata)
        {
            if (content is MemoryStream memoryStream && memoryStream.TryGetBuffer(out var segment))
            {
                Sign(request, segment.AsSpan(), in metadata);
                return;
            }

            Span<byte> contentHash = stackalloc byte[32];
            SHA256.HashData(content, contentHash);
            if (content.CanSeek)
                content.Position = 0;

            SignCore(request, contentHash, in metadata);
        }

        public static void Sign(HttpRequestMessage request, ReadOnlySpan<byte> content, in SigningMetadata metadata)
        {
            Span<byte> contentHash = stackalloc byte[32];
            SHA256.HashData(content, contentHash);
            SignCore(request, contentHash, in metadata);
        }

        private static void SignCore(HttpRequestMessage request, Span<byte> contentHash, in SigningMetadata metadata)
        {
            ValidateInput(request, metadata.ServiceName);
            UpdateRequestUri(metadata.BaseAddress, request);

            request.Headers.TryAddWithoutValidation(HeaderKeys.XAmzDateHeader, metadata.TimestampIso8601BasicDateTimeString);

            var host = AddConditionalHeaders(request, in metadata);

            if (!metadata.HasDefaultRequestHeaders && string.IsNullOrEmpty(request.RequestUri!.Query))
            {
                var authorizationHeader = SignFastPath(request, host, contentHash, in metadata);
                request.Headers.TryAddWithoutValidation(HeaderKeys.AuthorizationHeader, authorizationHeader);
                return;
            }

            SignSlowPath(request, contentHash, in metadata);
        }

        private static string SignFastPath(HttpRequestMessage request, string host, ReadOnlySpan<byte> contentHash, in SigningMetadata metadata)
        {
            var method = request.Method.Method;
            var timestamp = metadata.TimestampIso8601BasicDateTimeString;
            var useToken = metadata.Credentials.UseToken && metadata.Credentials.Token != null;
            var token = useToken ? metadata.Credentials.Token! : string.Empty;

            var signedHeadersSuffix = useToken ? SignedHeadersWithTokenSuffixBytes : SignedHeadersNoTokenSuffixBytes;
            var canonicalLen = method.Length
                               + CanonicalUriAndEmptyQueryBytes.Length
                               + Encoding.UTF8.GetByteCount(host)
                               + XAmzDateHeaderPrefixBytes.Length
                               + timestamp.Length
                               + (useToken ? XAmzSecurityTokenHeaderPrefixBytes.Length + Encoding.UTF8.GetByteCount(token) : 0)
                               + signedHeadersSuffix.Length
                               + 64;

            byte[]? rentedCanonical = null;
            Span<byte> canonicalBytes = canonicalLen <= 512
                ? stackalloc byte[canonicalLen]
                : (rentedCanonical = ArrayPool<byte>.Shared.Rent(canonicalLen)).AsSpan(0, canonicalLen);

            Span<byte> canonicalHash = stackalloc byte[32];
            try
            {
                var pos = 0;
                pos += Encoding.UTF8.GetBytes(method, canonicalBytes.Slice(pos));
                CanonicalUriAndEmptyQueryBytes.CopyTo(canonicalBytes.Slice(pos));
                pos += CanonicalUriAndEmptyQueryBytes.Length;

                pos += Encoding.UTF8.GetBytes(host, canonicalBytes.Slice(pos));
                XAmzDateHeaderPrefixBytes.CopyTo(canonicalBytes.Slice(pos));
                pos += XAmzDateHeaderPrefixBytes.Length;

                pos += Encoding.UTF8.GetBytes(timestamp, canonicalBytes.Slice(pos));

                if (useToken)
                {
                    XAmzSecurityTokenHeaderPrefixBytes.CopyTo(canonicalBytes.Slice(pos));
                    pos += XAmzSecurityTokenHeaderPrefixBytes.Length;
                    pos += Encoding.UTF8.GetBytes(token, canonicalBytes.Slice(pos));
                }

                signedHeadersSuffix.CopyTo(canonicalBytes.Slice(pos));
                pos += signedHeadersSuffix.Length;

                AuthorizationHeaderBuilder.WriteLowerHexUtf8(contentHash, canonicalBytes.Slice(pos));
                pos += 64;

                SHA256.HashData(canonicalBytes.Slice(0, pos), canonicalHash);
            }
            finally
            {
                if (rentedCanonical != null)
                {
                    rentedCanonical.AsSpan(0, canonicalLen).Clear();
                    ArrayPool<byte>.Shared.Return(rentedCanonical);
                }
            }

            // Build StringToSign directly in UTF-8 on the stack
            var region = metadata.RegionEndpoint.Region;
            var regionUtf8Len = Encoding.UTF8.GetByteCount(region);
            var stringToSignLen = StringToSignPrefixBytes.Length
                                  + timestamp.Length + 1
                                  + 8 + 1 + regionUtf8Len + CredentialScopeSuffixBytes.Length
                                  + 64;

            Span<byte> stringToSignBytes = stringToSignLen <= 256
                ? stackalloc byte[stringToSignLen]
                : new byte[stringToSignLen];

            var sPos = 0;
            StringToSignPrefixBytes.CopyTo(stringToSignBytes.Slice(sPos));
            sPos += StringToSignPrefixBytes.Length;

            sPos += Encoding.UTF8.GetBytes(timestamp, stringToSignBytes.Slice(sPos));
            stringToSignBytes[sPos++] = (byte) '\n';

            sPos += Encoding.UTF8.GetBytes(timestamp.AsSpan(0, 8), stringToSignBytes.Slice(sPos));
            stringToSignBytes[sPos++] = (byte) '/';

            sPos += Encoding.UTF8.GetBytes(region, stringToSignBytes.Slice(sPos));

            CredentialScopeSuffixBytes.CopyTo(stringToSignBytes.Slice(sPos));
            sPos += CredentialScopeSuffixBytes.Length;

            AuthorizationHeaderBuilder.WriteLowerHexUtf8(canonicalHash, stringToSignBytes.Slice(sPos));
            sPos += 64;

            var signedHeaders = useToken ? SignedHeadersWithToken : SignedHeadersNoToken;
            return AuthorizationHeaderBuilder.BuildFromUtf8StringToSign(stringToSignBytes.Slice(0, sPos), signedHeaders, in metadata);
        }

        private static void SignSlowPath(HttpRequestMessage request, Span<byte> contentHash, in SigningMetadata metadata)
        {
            // Names of the default headers can have any length, so array from the pool is taken when they don't fit
            var signedHeadersBuilder = new NoAllocStringBuilder(metadata.HasDefaultRequestHeaders ? stackalloc char[96] : stackalloc char[36], true);
            var builder = new NoAllocStringBuilder(stackalloc char[NoAllocStringBuilder.MaxStackAllocSize], true);
            try
            {
                CanonicalRequestBuilder.Build(request, in contentHash, in metadata, ref builder, ref signedHeadersBuilder);
                StringToSignBuilder.Build(ref builder, in metadata);
                var authorizationHeader = AuthorizationHeaderBuilder.Build(ref builder, ref signedHeadersBuilder, in metadata);

                request.Headers.TryAddWithoutValidation(HeaderKeys.AuthorizationHeader, authorizationHeader);
            }
            finally
            {
                builder.Dispose();
                signedHeadersBuilder.Dispose();
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string AddConditionalHeaders(HttpRequestMessage request, in SigningMetadata metadata)
        {
            if (metadata.Credentials.UseToken)
                request.Headers.TryAddWithoutValidation(HeaderKeys.XAmzSecurityTokenHeader, metadata.Credentials.Token);

            if (!request.Headers.NonValidated.TryGetValues(HeaderKeys.HostHeader, out var existingHostValues))
            {
                var host = request.RequestUri!.Host;
                request.Headers.TryAddWithoutValidation(HeaderKeys.HostHeader, host);
                return host;
            }

            foreach (var h in existingHostValues)
                return h;

            return request.RequestUri!.Host;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ValidateInput(HttpRequestMessage request, string serviceName)
        {
            if (serviceName == ServiceNames.S3 && request.Method == HttpMethod.Post)
                throw new NotSupportedException("S3 does not support POST. Use PUT instead.");
            if (request.Headers.NonValidated.Contains(HeaderKeys.XAmzDateHeader))
                throw new ArgumentException(GetHeaderExistsErrorMessage(HeaderKeys.XAmzDateHeader), nameof(request));
            if (request.Headers.NonValidated.Contains(HeaderKeys.AuthorizationHeader))
                throw new ArgumentException(GetHeaderExistsErrorMessage(HeaderKeys.AuthorizationHeader), nameof(request));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void UpdateRequestUri(Uri? baseAddress, HttpRequestMessage request)
        {
            var currentUri = request.RequestUri;
            if (currentUri != null && currentUri.IsAbsoluteUri)
                return;

            request.RequestUri = currentUri switch
            {
                null when baseAddress != null => baseAddress,
                null => throw new InvalidOperationException(InvalidRequestErrorMessage),
                _ when baseAddress != null => new Uri(baseAddress, currentUri),
                _ => throw new InvalidOperationException(InvalidRequestErrorMessage)
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string GetHeaderExistsErrorMessage(string header) => $"Request contains a header with name '{header}'";
    }
}
