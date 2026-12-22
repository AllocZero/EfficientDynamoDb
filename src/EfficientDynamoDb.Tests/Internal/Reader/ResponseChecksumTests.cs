using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Configs.Http;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Operations.GetItem;
using EfficientDynamoDb.Operations.Shared;
using EfficientDynamoDb.Tests.Internal.Crc;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Reader
{
    [TestFixture]
    public class ResponseChecksumTests
    {
        private const int LargeLength = 100_000; // Bigger than the 16KB read buffer, so checksum is accumulated over multiple reads

        [TestCase(10)]
        [TestCase(LargeLength)]
        public async Task GetItem_ValidChecksum_ShouldReturnItem(int length)
        {
            var context = CreateContext(length, isValid: true);

            (await GetDocumentAsync(context)).Item!["pk"].AsString().Length.ShouldBe(length);
            (await context.GetItemAsync<TestEntity>("pk"))!.Pk.Length.ShouldBe(length);
        }

        [TestCase(10)]
        [TestCase(LargeLength)]
        public async Task GetItem_InvalidChecksum_ShouldThrow(int length)
        {
            var context = CreateContext(length, isValid: false);

            await Should.ThrowAsync<ChecksumMismatchException>(() => GetDocumentAsync(context));
            await Should.ThrowAsync<ChecksumMismatchException>(async () => await context.GetItemAsync<TestEntity>("pk"));
        }

        private static Task<GetItemResponse> GetDocumentAsync(DynamoDbContext context) => context.LowLevel.GetItemAsync(new GetItemRequest
        {
            TableName = "test",
            Key = new PrimaryKey("pk", new AttributeValue(new StringAttributeValue("pk")))
        });

        private static DynamoDbContext CreateContext(int length, bool isValid)
        {
            var body = Encoding.UTF8.GetBytes($"{{\"Item\":{{\"pk\":{{\"S\":\"{new string('a', length)}\"}}}}}}");
            var crc = ReferenceCrc32.Append(0, body);
            return new DynamoDbContext(new DynamoDbContextConfig(RegionEndpoint.USEast1, new AwsCredentials("access", "secret"))
            {
                HttpClientFactory = new HttpClientFactoryStub(new HttpClient(new HandlerStub(body, isValid ? crc : crc + 1)))
            });
        }

        [DynamoDbTable("test")]
        private class TestEntity
        {
            [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
            public string Pk { get; set; } = null!;
        }

        private class HttpClientFactoryStub : IHttpClientFactory
        {
            private readonly HttpClient _client;

            public HttpClientFactoryStub(HttpClient client) => _client = client;

            public HttpClient CreateHttpClient() => _client;
        }

        private class HandlerStub : HttpMessageHandler
        {
            private readonly byte[] _body;
            private readonly uint _crc;

            public HandlerStub(byte[] body, uint crc)
            {
                _body = body;
                _crc = crc;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(_body) {Headers = {ContentLength = _body.Length}},
                    Headers = {{"x-amz-crc32", _crc.ToString()}}
                });
        }
    }
}
