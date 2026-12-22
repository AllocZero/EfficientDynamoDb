using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Configs.Http;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal
{
    [TestFixture]
    public class HttpApiTests
    {
        [TestCase(null, null, "https://dynamodb.us-east-1.amazonaws.com/")]
        [TestCase("http://localhost:8000", null, "http://localhost:8000/")]
        [TestCase("http://localhost:8000", "http://ignored:9000", "http://localhost:8000/")]
        [TestCase("proxy", "http://localhost:8000", "http://localhost:8000/proxy")]
        public async Task Send_ShouldUseConfiguredRequestUri(string? requestUri, string? baseAddress, string expectedUri)
        {
            var region = requestUri == null ? RegionEndpoint.USEast1 : RegionEndpoint.Create(RegionEndpoint.USEast1, requestUri);
            var handler = new StubHandler();
            using var client = new HttpClient(handler) {BaseAddress = baseAddress == null ? null : new Uri(baseAddress)};
            var context = CreateContext(region, client);

            // The URI is shared between requests, so the first one must not affect the second one
            for (var i = 0; i < 2; i++)
            {
                await context.DescribeTableAsync("table");
                handler.RequestUri.ShouldBe(expectedUri);
            }
        }

        [Test]
        public async Task Send_ShouldRequestGzip()
        {
            var handler = new StubHandler();
            using var client = new HttpClient(handler);

            await CreateContext(RegionEndpoint.USEast1, client).DescribeTableAsync("table");

            handler.AcceptEncoding.ShouldBe("gzip");
        }

        private static DynamoDbManagementContext CreateContext(RegionEndpoint region, HttpClient client) =>
            new DynamoDbManagementContext(new DynamoDbContextConfig(region, new AwsCredentials("access", "secret"))
            {
                HttpClientFactory = new StubHttpClientFactory(client)
            });

        private sealed class StubHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpClient _client;

            public StubHttpClientFactory(HttpClient client) => _client = client;

            public HttpClient CreateHttpClient() => _client;
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            public string? RequestUri { get; private set; }

            public string? AcceptEncoding { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestUri = request.RequestUri!.ToString();
                AcceptEncoding = request.Headers.AcceptEncoding.ToString();
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{}", Encoding.UTF8, "application/x-amz-json-1.0")
                });
            }
        }
    }
}
