using System;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Core;
using EfficientDynamoDb.Internal.Signing.Builders;
using EfficientDynamoDb.Internal.Signing.Crypto;
using Microsoft.IO;

namespace EfficientDynamoDb.Internal.Signing
{
    internal static class AwsRequestSigner
    {
        private const string InvalidRequestErrorMessage = "Request URI is invalid. It must either be an absolute URI or base address must be set";

        public static void Sign(HttpRequestMessage request, RecyclableMemoryStream content, in SigningMetadata metadata, SigningKeyCache signingKeyCache)
        {
            ValidateInput(request, metadata.ServiceName);
            UpdateRequestUri(metadata.BaseAddress, request);

            request.Headers.Add(HeaderKeys.XAmzDateHeader, metadata.TimestampIso8601BasicDateTimeString);

            Span<byte> contentHash = stackalloc byte[32];
            CalculateContentHash(content, ref contentHash);
            AddConditionalHeaders(request, in metadata);

            
            // By default there are no default headers and 36 bytes are enough for 3 main headers: host;x-amz-date;x-amz-security-token
            // Names of the default headers can have any length, so array from the pool is taken when they don't fit
            var signedHeadersBuilder = new NoAllocUtf8Builder(metadata.HasDefaultRequestHeaders ? stackalloc byte[96] : stackalloc byte[36], true);
            
            // We don't know exact buffer size, but without a session token the longest text is around 250 bytes, so the initial buffer should be enough
            // In worst case scenario array from the pool is taken
            var builder = new NoAllocUtf8Builder(stackalloc byte[NoAllocUtf8Builder.MaxStackAllocSize], true);
            try
            {
                CanonicalRequestBuilder.Build(request, in contentHash, in metadata, ref builder, ref signedHeadersBuilder);
                StringToSignBuilder.Build(ref builder, in metadata);
                var authorizationHeader = AuthorizationHeaderBuilder.
                    Build(ref builder, ref signedHeadersBuilder, in metadata, signingKeyCache);
                
                request.Headers.TryAddWithoutValidation(HeaderKeys.AuthorizationHeader, authorizationHeader);
            }
            finally
            {
                builder.Dispose();
                signedHeadersBuilder.Dispose();
            }
        }
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void CalculateContentHash(RecyclableMemoryStream stream, ref Span<byte> hash)
        {
            var sequence = stream.GetReadOnlySequence();

            var data = sequence.IsSingleSegment ? sequence.First : stream.GetBuffer();

            SHA256.HashData(data.Span.Slice(0, (int)sequence.Length), hash);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AddConditionalHeaders(HttpRequestMessage request, in SigningMetadata metadata)
        {
            if (metadata.Credentials.UseToken)
                request.Headers.Add(HeaderKeys.XAmzSecurityTokenHeader, metadata.Credentials.Token);
            // Skipping validation is only safe because the value comes from Uri.Host, which is already parsed and can't contain new lines.
            // Any other source, e.g. a raw string, has to be validated.
            if (!request.Headers.Contains(HeaderKeys.HostHeader))
                request.Headers.TryAddWithoutValidation(HeaderKeys.HostHeader, request.RequestUri!.Host);
            // if (RegionEndpoint.ServiceName == ServiceNames.S3)
                // request.Headers.Add(HeaderKeys.XAmzContentSha256Header, contentHash);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ValidateInput(HttpRequestMessage request, string serviceName)
        {
            if (serviceName == ServiceNames.S3 && request.Method == HttpMethod.Post)
                throw new NotSupportedException("S3 does not support POST. Use PUT instead.");
            if (request.Headers.Contains(HeaderKeys.XAmzDateHeader))
                throw new ArgumentException(GetHeaderExistsErrorMessage(HeaderKeys.XAmzDateHeader), nameof(request));
            if (request.Headers.Authorization != null || request.Headers.Contains(HeaderKeys.AuthorizationHeader))
                throw new ArgumentException(GetHeaderExistsErrorMessage(HeaderKeys.AuthorizationHeader), nameof(request));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void UpdateRequestUri(Uri? baseAddress, HttpRequestMessage request)
        {
            request.RequestUri = request.RequestUri switch
            {
                null when baseAddress != null => baseAddress,
                null => throw new InvalidOperationException(InvalidRequestErrorMessage),
                _ when !request.RequestUri.IsAbsoluteUri && baseAddress != null => new Uri(baseAddress, request.RequestUri),
                _ when !request.RequestUri.IsAbsoluteUri && baseAddress == null => throw new InvalidOperationException(InvalidRequestErrorMessage),
                { } currentUri => currentUri
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string GetHeaderExistsErrorMessage(string header) => $"Request contains a header with name '{header}'";
    }
}
