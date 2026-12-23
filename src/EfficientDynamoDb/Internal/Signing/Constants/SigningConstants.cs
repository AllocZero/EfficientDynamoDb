using System;

namespace EfficientDynamoDb.Internal.Signing.Constants
{
    internal static class SigningConstants
    {
        public static ReadOnlySpan<byte> Aws4AlgorithmTag => "AWS4-HMAC-SHA256"u8;
        
        public const string AwsSignTerminator = "aws4_request";

        /// <summary>
        /// Part of the credential scope that follows the region. The service is always <see cref="Internal.Constants.ServiceNames.DynamoDb"/>, including DynamoDB Streams.
        /// </summary>
        public static ReadOnlySpan<byte> CredentialScopeSuffix => "/dynamodb/aws4_request"u8;

        /// <summary>
        /// Pre-computed SHA256 hash for empty body. Used for performance reasons.
        /// </summary>
        public const string EmptyBodySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    }
}