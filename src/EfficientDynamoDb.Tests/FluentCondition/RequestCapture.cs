using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Configs.Http;
using Shouldly;

namespace EfficientDynamoDb.Tests.FluentCondition
{
    /// <summary>
    /// Captures the body of the last request instead of sending it, so tests can check expressions exactly as DynamoDB receives them.
    /// </summary>
    internal sealed class RequestCapture : HttpMessageHandler, IHttpClientFactory
    {
        private readonly HttpClient _httpClient;
        private JsonElement _body;

        public DynamoDbContext Context { get; }

        public RequestCapture()
        {
            _httpClient = new HttpClient(this);
            Context = new DynamoDbContext(new DynamoDbContextConfig(RegionEndpoint.USEast1, new AwsCredentials("access", "secret")) {HttpClientFactory = this});
        }

        public HttpClient CreateHttpClient() => _httpClient;

        public void ShouldHaveExpression(string propertyName, string expression) => GetProperty(propertyName).ShouldBe(expression);

        /// <param name="names">Space separated attribute names in the order of their #f placeholders.</param>
        public void ShouldHaveNames(string names)
        {
            var expected = names.Split(' ').Select((name, i) => $"\"#f{i}\":\"{name}\"");
            GetProperty("ExpressionAttributeNames").ShouldBe($"{{{string.Join(",", expected)}}}");
        }

        /// <param name="values">Attribute values in the order of their :v placeholders.</param>
        public void ShouldHaveValues(params string[] values)
        {
            var expected = values.Select((value, i) => $"\":v{i}\":{value}");
            GetProperty("ExpressionAttributeValues").ShouldBe(values.Length == 0 ? null : $"{{{string.Join(",", expected)}}}");
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var stream = new MemoryStream();
            await request.Content!.CopyToAsync(stream, cancellationToken);
            using var document = JsonDocument.Parse(stream.ToArray());
            _body = document.RootElement.Clone();

            return new HttpResponseMessage(HttpStatusCode.OK) {Content = new StringContent("{}")};
        }

        private string? GetProperty(string name) => _body.TryGetProperty(name, out var value) ? value.ToString() : null;
    }
}
