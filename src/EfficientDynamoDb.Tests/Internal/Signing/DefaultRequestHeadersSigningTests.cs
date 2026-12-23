using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Operations.GetItem;
using EfficientDynamoDb.Operations.Shared;
using NUnit.Framework;
using Shouldly;
using IHttpClientFactory = EfficientDynamoDb.Configs.Http.IHttpClientFactory;

namespace EfficientDynamoDb.Tests.Internal.Signing
{
    [TestFixture]
    public class DefaultRequestHeadersSigningTests
    {
        [Test]
        public async Task Request_WithDefaultHeaders_ShouldSignAllHeaders([Values(1, 2, 10, 50)] int headersCount, [Values(null, "token")] string? token)
        {
            var handler = new CapturingHandler();
            using var client = new HttpClient(handler);
            for (var i = 0; i < headersCount; i++)
                client.DefaultRequestHeaders.Add($"x-company-correlation-identifier-{i:00}", $"value-{i}");

            var config = new DynamoDbContextConfig(RegionEndpoint.USEast1, new AwsCredentials("access", "secret", token))
            {
                HttpClientFactory = new SingleHttpClientFactory(client)
            };
            var context = new DynamoDbContext(config);

            await context.LowLevel.GetItemAsync(new GetItemRequest
            {
                TableName = "table",
                Key = new PrimaryKey("pk", new AttributeValue(new StringAttributeValue("value")))
            });

            var signedHeaders = Enumerable.Range(0, headersCount).Select(i => $"x-company-correlation-identifier-{i:00}")
                .Concat(new[] {"accept-encoding", "host", "x-amz-date"})
                .Concat(token == null ? Array.Empty<string>() : new[] {"x-amz-security-token"})
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            handler.Authorization.ShouldBe(CreateAuthorization(handler.Headers!, handler.Body!, signedHeaders));
        }

        // Straightforward SigV4 written independently from the library implementation
        private static string CreateAuthorization(HttpRequestHeaders headers, byte[] body, string[] signedHeaders)
        {
            var timestamp = headers.GetValues("x-amz-date").Single();
            var date = timestamp.Substring(0, 8);
            var scope = $"{date}/us-east-1/dynamodb/aws4_request";
            var names = string.Join(";", signedHeaders);
            var canonicalHeaders = string.Concat(signedHeaders.Select(x => $"{x}:{headers.GetValues(x).Single()}\n"));
            var canonicalRequest = $"POST\n/\n\n{canonicalHeaders}\n{names}\n{Hex(SHA256.HashData(body))}";
            var stringToSign = $"AWS4-HMAC-SHA256\n{timestamp}\n{scope}\n{Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)))}";
            var key = new[] {date, "us-east-1", "dynamodb", "aws4_request"}.Aggregate(Encoding.UTF8.GetBytes("AWS4secret"), Hmac);

            return $"AWS4-HMAC-SHA256 Credential=access/{scope}, SignedHeaders={names}, Signature={Hex(Hmac(key, stringToSign))}";
        }

        private static byte[] Hmac(byte[] key, string data) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));

        private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

        private class CapturingHandler : HttpMessageHandler
        {
            public HttpRequestHeaders? Headers { get; private set; }

            public string? Authorization { get; private set; }

            public byte[]? Body { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Headers = request.Headers;
                Authorization = request.Headers.GetValues("Authorization").Single();
                Body = await request.Content!.ReadAsByteArrayAsync(cancellationToken);

                return new HttpResponseMessage(HttpStatusCode.OK) {Content = new StringContent("{}", Encoding.UTF8, "application/x-amz-json-1.0")};
            }
        }

        private class SingleHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpClient _client;

            public SingleHttpClientFactory(HttpClient client) => _client = client;

            public HttpClient CreateHttpClient() => _client;
        }
    }
}
