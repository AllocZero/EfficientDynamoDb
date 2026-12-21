using System;
using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Core;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Internal.Signing.Constants;
using EfficientDynamoDb.Internal.Signing.Crypto;

namespace EfficientDynamoDb.Internal.Signing.Builders
{
    internal static class AuthorizationHeaderBuilder
    {
        private const int MaxStackAllocSize = 256;

        public static string Build(ref NoAllocStringBuilder builder, ref NoAllocStringBuilder signedHeadersBuilder, in SigningMetadata metadata,
            SigningKeyCache signingKeyCache)
        {
            // The following pseudocode shows the construction of the Authorization header value.
            //
            //   <algorithm> Credential=<access key id>/<credential scope>, SignedHeaders=<signed headers>, Signature=<signature>
            //
            // Note the following:
            //
            // - There is no comma between the algorithm and Credential. However, the SignedHeaders
            //   and Signature are separated from the preceding values with a comma.
            // - The Credential value starts with the access key id, which is followed by a forward
            //   slash (/), which is followed by the credential scope. The secret access key is
            //   used to derive the signing key for the signature, but is not included in the
            //   signing information sent in the request.
            //
            // Calculate the signature. To do this, use the derived signing key and the
            // string to sign as inputs to the keyed hash function. After you calculate the
            // signature, convert the binary value to a hexadecimal representation.
            Span<byte> signature = stackalloc byte[HMACSHA256.HashSizeInBytes];
            ComputeSignature(signingKeyCache.GetOrDerive(in metadata), builder.GetBuffer(), signature);

            builder.Clear();
            builder.Append(SigningConstants.Aws4AlgorithmTag);
            builder.Append(" Credential=");
            builder.Append(metadata.Credentials.AccessKey);
            builder.Append('/');

            // Credential Scope
            builder.AppendCredentialScope(metadata);

            builder.Append(", SignedHeaders=");
            builder.Append(signedHeadersBuilder.GetBuffer());
            builder.Append(", Signature=");

            foreach (var item in signature)
            {
                builder.Append(HexAlphabet.Lowercase[item >> 4]);
                builder.Append(HexAlphabet.Lowercase[item & 0xF]);
            }

            // The header is added without validation, so characters that would break out of the header value have to be rejected here.
            // The value is not included in the message because it contains credentials.
            if (builder.GetBuffer().IndexOfAny('\r', '\n', '\0') >= 0)
                throw new FormatException("AWS access key and region can't contain new-line or NUL characters.");

            return builder.ToString();
        }

        private static void ComputeSignature(ReadOnlySpan<byte> signingKey, ReadOnlySpan<char> stringToSign, Span<byte> signature)
        {
            var utf8Length = Encoding.UTF8.GetByteCount(stringToSign);
            byte[]? rentedBuffer = null;

            var source = utf8Length <= MaxStackAllocSize
                ? stackalloc byte[utf8Length]
                : rentedBuffer = ArrayPool<byte>.Shared.Rent(utf8Length);

            try
            {
                var sourceDataSize = Encoding.UTF8.GetBytes(stringToSign, source);
                HMACSHA256.HashData(signingKey, source.Slice(0, sourceDataSize), signature);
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
    }
}