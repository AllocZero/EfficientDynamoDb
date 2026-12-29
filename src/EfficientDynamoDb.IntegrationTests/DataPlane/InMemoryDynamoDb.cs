using System.Net.Http.Headers;
using System.Text;
using InMemoryAws;
using InMemoryAws.Http;
using IHttpClientFactory = EfficientDynamoDb.Configs.Http.IHttpClientFactory;

namespace EfficientDynamoDb.IntegrationTests.DataPlane;

/// <summary>
/// Serves DynamoDB requests from an in-process <see cref="InMemoryAwsCloud"/> that already contains the test table.
/// </summary>
internal sealed class InMemoryDynamoDb : IHttpClientFactory
{
    private readonly HttpClient _httpClient;

    public InMemoryDynamoDb(string region)
    {
        var cloud = new InMemoryAwsCloud { CurrentRegion = region };
        _httpClient = new HttpClient(new InMemoryAwsHttpMessageHandler(cloud, AwsServiceType.DynamoDb));
        CreateTestTable(AwsServiceEndpoints.GetServiceUrl(cloud, AwsServiceType.DynamoDb));
    }

    public HttpClient CreateHttpClient() => _httpClient;

    // EfficientDynamoDb has no CreateTable operation, so the request is sent by hand.
    private void CreateTestTable(Uri serviceUrl)
    {
        const string body = $$"""
            {
              "TableName": "{{TestHelper.TestTableName}}",
              "AttributeDefinitions": [
                { "AttributeName": "pk", "AttributeType": "S" },
                { "AttributeName": "sk", "AttributeType": "S" }
              ],
              "KeySchema": [
                { "AttributeName": "pk", "KeyType": "HASH" },
                { "AttributeName": "sk", "KeyType": "RANGE" }
              ],
              "BillingMode": "PAY_PER_REQUEST"
            }
            """;

        using var request = new HttpRequestMessage(HttpMethod.Post, serviceUrl)
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/x-amz-json-1.0"))
        };
        request.Headers.Add("X-Amz-Target", "DynamoDB_20120810.CreateTable");

        using var response = _httpClient.Send(request);
        response.EnsureSuccessStatusCode();
    }
}
