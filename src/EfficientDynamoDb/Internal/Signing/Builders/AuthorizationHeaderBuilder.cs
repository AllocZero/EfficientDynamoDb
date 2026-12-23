using System;
using System.Security.Cryptography;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Internal.Core;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Internal.Signing.Constants;
using EfficientDynamoDb.Internal.Signing.Crypto;

namespace EfficientDynamoDb.Internal.Signing.Builders
{
    internal static class AuthorizationHeaderBuilder
    {
        public static string Build(ref NoAllocUtf8Builder builder, ref NoAllocUtf8Builder signedHeadersBuilder, in SigningMetadata metadata,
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
            HMACSHA256.HashData(signingKeyCache.GetOrDerive(in metadata), builder.GetBuffer(), signature);
            builder.Clear();

            builder.Append(SigningConstants.Aws4AlgorithmTag);
            builder.Append(" Credential="u8);
            builder.Append(metadata.Credentials.AccessKey);
            builder.Append('/');

            // Credential Scope
            builder.AppendCredentialScope(metadata);

            builder.Append(", SignedHeaders="u8);
            builder.Append(signedHeadersBuilder.GetBuffer());
            builder.Append(", Signature="u8);

            builder.AppendLowercaseHex(signature);

            // The header is added without validation, so characters that would break out of the header value have to be rejected here.
            // The value is not included in the message because it contains credentials.
            if (builder.GetBuffer().IndexOfAny((byte) '\r', (byte) '\n', (byte) '\0') >= 0)
                throw new FormatException("AWS access key and region can't contain new-line or NUL characters.");

            return builder.ToString();
        }
    }
}