using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Core;
using EfficientDynamoDb.Internal.Signing.Constants;

namespace EfficientDynamoDb.Internal.Signing.Builders
{
    internal static class AuthorizationHeaderBuilder
    {
        private const int MaxStackAllocSize = 256;

        private static ReadOnlySpan<byte> Aws4PrefixBytes => "AWS4"u8;
        private static ReadOnlySpan<byte> DynamoDbServiceBytes => "dynamodb"u8;
        private static ReadOnlySpan<byte> AwsSignTerminatorBytes => "aws4_request"u8;
        private static ReadOnlySpan<byte> LowercaseHexBytes => "0123456789abcdef"u8;

        private sealed class SigningKeyCacheEntry
        {
            public readonly string SecretKey;
            public readonly string Region;
            public readonly int DateDayNumber;
            public readonly byte[] SigningKey;

            public SigningKeyCacheEntry(string secretKey, string region, int dateDayNumber, byte[] signingKey)
            {
                SecretKey = secretKey;
                Region = region;
                DateDayNumber = dateDayNumber;
                SigningKey = signingKey;
            }
        }

        private static SigningKeyCacheEntry? _cachedSigningKey;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static byte[] GetOrComputeSigningKey(in SigningMetadata metadata)
        {
            var secretKey = metadata.Credentials.SecretKey;
            var region = metadata.RegionEndpoint.Region;
            var dayNumber = metadata.DateDayNumber;

            var cached = Volatile.Read(ref _cachedSigningKey);
            if (cached != null &&
                cached.DateDayNumber == dayNumber &&
                (ReferenceEquals(cached.SecretKey, secretKey) || string.Equals(cached.SecretKey, secretKey, StringComparison.Ordinal)) &&
                (ReferenceEquals(cached.Region, region) || string.Equals(cached.Region, region, StringComparison.Ordinal)))
            {
                return cached.SigningKey;
            }

            return ComputeAndCacheSigningKey(secretKey, region, dayNumber, metadata.TimestampIso8601BasicDateString);
        }

        private static byte[] ComputeAndCacheSigningKey(string secretKey, string region, int dayNumber, ReadOnlySpan<char> dateChars)
        {
            var secretKeyUtf8Len = Encoding.UTF8.GetByteCount(secretKey);
            var kSecretLen = 4 + secretKeyUtf8Len;
            byte[]? rentedSecret = null;
            Span<byte> kSecret = kSecretLen <= 128
                ? stackalloc byte[kSecretLen]
                : (rentedSecret = ArrayPool<byte>.Shared.Rent(kSecretLen)).AsSpan(0, kSecretLen);

            try
            {
                Aws4PrefixBytes.CopyTo(kSecret);
                Encoding.UTF8.GetBytes(secretKey, kSecret.Slice(4));

                Span<byte> dateBytes = stackalloc byte[8];
                Encoding.UTF8.GetBytes(dateChars, dateBytes);

                Span<byte> kDate = stackalloc byte[32];
                HMACSHA256.HashData(kSecret, dateBytes, kDate);

                var regionByteCount = Encoding.UTF8.GetByteCount(region);
                Span<byte> regionBytes = regionByteCount <= 64 ? stackalloc byte[regionByteCount] : new byte[regionByteCount];
                Encoding.UTF8.GetBytes(region, regionBytes);

                Span<byte> kRegion = stackalloc byte[32];
                HMACSHA256.HashData(kDate, regionBytes, kRegion);

                Span<byte> kService = stackalloc byte[32];
                HMACSHA256.HashData(kRegion, DynamoDbServiceBytes, kService);

                var signingKey = new byte[32];
                HMACSHA256.HashData(kService, AwsSignTerminatorBytes, signingKey);

                Volatile.Write(ref _cachedSigningKey, new SigningKeyCacheEntry(secretKey, region, dayNumber, signingKey));
                return signingKey;
            }
            finally
            {
                kSecret.Clear();
                if (rentedSecret != null)
                    ArrayPool<byte>.Shared.Return(rentedSecret);
            }
        }

        public static string Build(ref NoAllocStringBuilder builder, ref NoAllocStringBuilder signedHeadersBuilder, in SigningMetadata metadata)
        {
            var stringToSignChars = builder.GetBuffer();
            var utf8Length = Encoding.UTF8.GetByteCount(stringToSignChars);
            byte[]? rentedBuffer = null;
            Span<byte> stringToSignBytes = utf8Length <= MaxStackAllocSize
                ? stackalloc byte[utf8Length]
                : (rentedBuffer = ArrayPool<byte>.Shared.Rent(utf8Length)).AsSpan(0, utf8Length);

            try
            {
                Encoding.UTF8.GetBytes(stringToSignChars, stringToSignBytes);
                return BuildFromUtf8StringToSign(stringToSignBytes, signedHeadersBuilder.GetBuffer(), in metadata);
            }
            finally
            {
                if (rentedBuffer != null)
                {
                    rentedBuffer.AsSpan(0, utf8Length).Clear();
                    ArrayPool<byte>.Shared.Return(rentedBuffer);
                }
            }
        }

        internal static string BuildFromUtf8StringToSign(ReadOnlySpan<byte> stringToSignUtf8, ReadOnlySpan<char> signedHeaders, in SigningMetadata metadata)
        {
            var signingKey = GetOrComputeSigningKey(in metadata);

            Span<byte> signature = stackalloc byte[32];
            HMACSHA256.HashData(signingKey, stringToSignUtf8, signature);

            return FormatAuthorizationHeader(in metadata, signedHeaders, signature);
        }

        internal static unsafe string FormatAuthorizationHeader(in SigningMetadata metadata, ReadOnlySpan<char> signedHeaders, ReadOnlySpan<byte> signature)
        {
            var accessKey = metadata.Credentials.AccessKey;
            var timestamp = metadata.TimestampIso8601BasicDateTimeString;
            var region = metadata.RegionEndpoint.Region;

            // Format:
            // "AWS4-HMAC-SHA256 Credential=" (28)
            // + accessKey
            // + "/" (1) + YYYYMMDD (8) + "/" (1) + region + "/dynamodb/aws4_request, SignedHeaders=" (38)
            // + signedHeaders
            // + ", Signature=" (12) + 64 hex chars
            const string prefix = "AWS4-HMAC-SHA256 Credential=";
            const string middle = "/dynamodb/aws4_request, SignedHeaders=";
            const string sigPrefix = ", Signature=";

            var totalLength = prefix.Length + accessKey.Length + 1 + 8 + 1 + region.Length + middle.Length + signedHeaders.Length + sigPrefix.Length + 64;

            fixed (char* signedHeadersPtr = signedHeaders)
            fixed (byte* sigPtr = signature)
            {
                return string.Create(totalLength, (accessKey, timestamp, region, (IntPtr) signedHeadersPtr, signedHeaders.Length, (IntPtr) sigPtr), static (span, state) =>
                {
                    var pos = 0;
                    prefix.AsSpan().CopyTo(span.Slice(pos));
                    pos += prefix.Length;

                    state.accessKey.AsSpan().CopyTo(span.Slice(pos));
                    pos += state.accessKey.Length;

                    span[pos++] = '/';

                    state.timestamp.AsSpan(0, 8).CopyTo(span.Slice(pos));
                    pos += 8;

                    span[pos++] = '/';

                    state.region.AsSpan().CopyTo(span.Slice(pos));
                    pos += state.region.Length;

                    middle.AsSpan().CopyTo(span.Slice(pos));
                    pos += middle.Length;

                    var sh = new ReadOnlySpan<char>((void*) state.Item4, state.Length);
                    sh.CopyTo(span.Slice(pos));
                    pos += sh.Length;

                    sigPrefix.AsSpan().CopyTo(span.Slice(pos));
                    pos += sigPrefix.Length;

                    var sig = new ReadOnlySpan<byte>((void*) state.Item6, 32);
                    var hex = HexAlphabet.Lowercase;
                    for (var i = 0; i < 32; i++)
                    {
                        var b = sig[i];
                        span[pos++] = hex[b >> 4];
                        span[pos++] = hex[b & 0xF];
                    }
                });
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void WriteLowerHexUtf8(ReadOnlySpan<byte> hash, Span<byte> destination)
        {
            var hex = LowercaseHexBytes;
            for (var i = 0; i < hash.Length; i++)
            {
                var b = hash[i];
                destination[i * 2] = hex[b >> 4];
                destination[i * 2 + 1] = hex[b & 0xF];
            }
        }
    }
}
