using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Signing;
using EfficientDynamoDb.Internal.Signing.Crypto;
using Microsoft.IO;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Signing
{
    [TestFixture]
    public class AwsRequestSignerTests
    {
        private const string Body = "{\"TableName\":\"Zürich\"}";
        private static readonly DateTime Timestamp = new DateTime(2026, 12, 21, 23, 59, 59, DateTimeKind.Utc);
        private static readonly RecyclableMemoryStreamManager StreamManager = new RecyclableMemoryStreamManager();

        [TestCase(null)]
        [TestCase("short-token")]
        public void Sign_ShouldMatchReferenceImplementation(string? token)
        {
            using var request = Sign(new AwsCredentials("access", "secret", token), Timestamp);

            AssertSigned(request, "access", "secret", token, "us-east-1", "20261221T235959Z");
        }

        [Test]
        public void Sign_LongToken_ShouldMatchReferenceImplementation()
        {
            var token = new string('t', 2000);
            using var request = Sign(new AwsCredentials("access", "secret", token), Timestamp);

            AssertSigned(request, "access", "secret", token, "us-east-1", "20261221T235959Z");
        }

        [Test]
        public void Sign_AnyLength_ShouldMatchReferenceImplementation([Values] bool withDefaultHeaders)
        {
            using var client = new HttpClient();
            var extraHeaders = Array.Empty<(string, string)>();
            if (withDefaultHeaders)
            {
                client.DefaultRequestHeaders.Add("x-custom", "Zürich €");
                extraHeaders = new[] {("x-custom", "Zürich €")};
            }

            // Covers texts that fit into the initial buffer, fill it exactly and require it to grow
            for (var length = 1; length <= 700; length++)
            {
                var value = new string('a', length);

                using var longToken = Sign(new AwsCredentials("access", "secret", value), Timestamp, client: client);
                AssertSigned(longToken, "access", "secret", value, "us-east-1", "20261221T235959Z", extraHeaders);

                using var longAccessKey = Sign(new AwsCredentials(value, "secret"), Timestamp, client: client);
                AssertSigned(longAccessKey, value, "secret", null, "us-east-1", "20261221T235959Z", extraHeaders);
            }
        }

        [Test]
        public void Sign_WithDefaultRequestHeaders_ShouldSignThem()
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.Add("x-custom", "value");
            using var message = new HttpRequestMessage(HttpMethod.Post, RegionEndpoint.USEast1.BuildRequestUri(ServiceNames.DynamoDb));
            message.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip");
            using var request = Sign(new AwsCredentials("access", "secret", "token"), Timestamp, client: client, message: message);

            AssertSigned(request, "access", "secret", "token", "us-east-1", "20261221T235959Z", ("accept-encoding", "gzip"), ("x-custom", "value"));
        }

        [Test]
        public void Sign_SharedCache_ShouldDeriveNewKeyWhenAnyInputChanges()
        {
            var cache = new SigningKeyCache();
            var nextDay = Timestamp.AddSeconds(1);

            Verify("secret", null, "us-east-1", Timestamp, "20261221T235959Z");
            Verify("secret", null, "us-east-1", nextDay, "20261222T000000Z");
            Verify("rotated", null, "us-east-1", nextDay, "20261222T000000Z");
            Verify("rotated", "token", "us-east-1", nextDay, "20261222T000000Z");
            Verify("rotated", "token", "eu-west-1", nextDay, "20261222T000000Z");
            Verify("secret", null, "us-east-1", Timestamp, "20261221T235959Z");

            void Verify(string secretKey, string? token, string region, DateTime timestamp, string expectedTimestamp)
            {
                using var request = Sign(new AwsCredentials("access", secretKey, token), timestamp, region, cache: cache);
                AssertSigned(request, "access", secretKey, token, region, expectedTimestamp);
            }
        }

        [Test]
        public void SigningKeyCache_EqualCredentialsInstances_ShouldReuseKey()
        {
            var cache = new SigningKeyCache();

            var first = cache.GetOrDerive(CreateMetadata());
            var second = cache.GetOrDerive(CreateMetadata());

            (first == second).ShouldBeTrue(); // Span equality checks that both point to the same memory

            static SigningMetadata CreateMetadata()
            {
                using var client = new HttpClient();
                return new SigningMetadata(RegionEndpoint.USEast1, new AwsCredentials("access", new string("secret")), Timestamp,
                    client.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
            }
        }

        [TestCase("token\n")]
        [TestCase("token\r\nx-injected: value")]
        public void Sign_TokenWithNewLine_ShouldThrow(string token)
        {
            Should.Throw<FormatException>(() => Sign(new AwsCredentials("access", "secret", token), Timestamp));
        }

        [TestCase("access\n", "us-east-1")]
        [TestCase("access\r\nx-injected: value", "us-east-1")]
        [TestCase("access\0", "us-east-1")]
        [TestCase("access", "us-east-1\r\nx-injected: value")]
        public void Sign_AuthorizationWithInvalidCharacters_ShouldThrowWithoutExposingValue(string accessKey, string region)
        {
            // Request URI is overridden, so region is only used for signing
            var endpoint = RegionEndpoint.Create(region, "http://localhost:8000");

            var exception = Should.Throw<FormatException>(() => Sign(new AwsCredentials(accessKey, "secret"), Timestamp, endpoint));

            exception.Message.ShouldNotContain("access\n");
            exception.Message.ShouldNotContain("x-injected");
        }

        private static HttpRequestMessage Sign(AwsCredentials credentials, DateTime timestamp, string region = "us-east-1", HttpClient? client = null,
            SigningKeyCache? cache = null, HttpRequestMessage? message = null)
        {
            return Sign(credentials, timestamp, RegionEndpoint.Create(region), client, cache, message);
        }

        private static HttpRequestMessage Sign(AwsCredentials credentials, DateTime timestamp, RegionEndpoint endpoint, HttpClient? client = null,
            SigningKeyCache? cache = null, HttpRequestMessage? message = null)
        {
            var request = message ?? new HttpRequestMessage(HttpMethod.Post, endpoint.BuildRequestUri(ServiceNames.DynamoDb));
            using var stream = new RecyclableMemoryStream(StreamManager);
            stream.Write(Encoding.UTF8.GetBytes(Body));
            using var defaultClient = new HttpClient();
            var metadata = new SigningMetadata(endpoint, credentials, timestamp, (client ?? defaultClient).DefaultRequestHeaders, null, ServiceNames.DynamoDb);

            AwsRequestSigner.Sign(request, stream, in metadata, cache ?? new SigningKeyCache());
            return request;
        }

        // Straightforward SigV4 written independently from the optimized implementation.
        private static void AssertSigned(HttpRequestMessage request, string accessKey, string secretKey, string? token, string region, string timestamp,
            params (string Name, string Value)[] extraHeaders)
        {
            var headers = extraHeaders.Append(("host", $"dynamodb.{region}.amazonaws.com")).Append(("x-amz-date", timestamp));
            if (token != null)
                headers = headers.Append(("x-amz-security-token", token));
            var sorted = headers.OrderBy(x => x.Item1, StringComparer.Ordinal).ToArray();

            foreach (var (name, value) in sorted.Except(extraHeaders))
                request.Headers.GetValues(name).ShouldBe(new[] {value});

            var date = timestamp.Substring(0, 8);
            var signedHeaders = string.Join(";", sorted.Select(x => x.Item1));
            var canonicalRequest = $"POST\n/\n\n{string.Concat(sorted.Select(x => $"{x.Item1}:{x.Item2}\n"))}\n{signedHeaders}\n{Hex(SHA256.HashData(Encoding.UTF8.GetBytes(Body)))}";
            var scope = $"{date}/{region}/dynamodb/aws4_request";
            var stringToSign = $"AWS4-HMAC-SHA256\n{timestamp}\n{scope}\n{Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)))}";
            var key = new[] {date, region, "dynamodb", "aws4_request"}.Aggregate(Encoding.UTF8.GetBytes("AWS4" + secretKey), Hmac);

            request.Headers.GetValues("Authorization").Single().ShouldBe(
                $"AWS4-HMAC-SHA256 Credential={accessKey}/{scope}, SignedHeaders={signedHeaders}, Signature={Hex(Hmac(key, stringToSign))}");
        }

        private static byte[] Hmac(byte[] key, string data) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));

        private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    }
}
