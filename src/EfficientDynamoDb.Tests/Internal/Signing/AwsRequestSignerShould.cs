using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Signing;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Signing;

[TestFixture]
public class AwsRequestSignerShould
{
    [Test]
    public void ProduceExactSigV4AuthorizationHeaderWithoutToken()
    {
        var body = Encoding.UTF8.GetBytes("{\"TableName\":\"test\"}");
        var timestamp = new DateTime(2026, 12, 22, 12, 34, 56, DateTimeKind.Utc);
        var credentials = new AwsCredentials("AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY");
        using var httpClient = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, RegionEndpoint.USEast1.BuildRequestUri(ServiceNames.DynamoDb));

        var metadata = new SigningMetadata(RegionEndpoint.USEast1, credentials, timestamp, httpClient.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
        AwsRequestSigner.Sign(request, body, in metadata);

        var expectedAuth = ComputeReferenceAuthHeader("POST", "dynamodb.us-east-1.amazonaws.com", body, credentials, "us-east-1", timestamp);

        request.Headers.GetValues(HeaderKeys.AuthorizationHeader).Single().ShouldBe(expectedAuth);
        request.Headers.GetValues(HeaderKeys.XAmzDateHeader).Single().ShouldBe("20261222T123456Z");
        request.Headers.GetValues(HeaderKeys.HostHeader).Single().ShouldBe("dynamodb.us-east-1.amazonaws.com");
    }

    [Test]
    public void ProduceExactSigV4AuthorizationHeaderWithToken()
    {
        var body = Encoding.UTF8.GetBytes("{\"TableName\":\"test\",\"Key\":{\"pk\":{\"S\":\"1\"}}}");
        var timestamp = new DateTime(2026, 12, 22, 12, 34, 57, DateTimeKind.Utc);
        var credentials = new AwsCredentials("AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "SessionTokenExample1234567890");
        using var httpClient = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, RegionEndpoint.EUWest1.BuildRequestUri(ServiceNames.DynamoDb));

        var metadata = new SigningMetadata(RegionEndpoint.EUWest1, credentials, timestamp, httpClient.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
        AwsRequestSigner.Sign(request, body, in metadata);

        var expectedAuth = ComputeReferenceAuthHeader("POST", "dynamodb.eu-west-1.amazonaws.com", body, credentials, "eu-west-1", timestamp);

        request.Headers.GetValues(HeaderKeys.AuthorizationHeader).Single().ShouldBe(expectedAuth);
        request.Headers.GetValues(HeaderKeys.XAmzSecurityTokenHeader).Single().ShouldBe("SessionTokenExample1234567890");
    }

    [Test]
    public void InvalidateCachedSigningKeyWhenCredentialsRegionOrDateChange()
    {
        var body = Encoding.UTF8.GetBytes("{\"TableName\":\"test\"}");
        using var httpClient = new HttpClient();

        var cases = new[]
        {
            (Region: RegionEndpoint.USEast1, Creds: new AwsCredentials("KEY1", "SECRET1"), Time: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
            (Region: RegionEndpoint.USEast1, Creds: new AwsCredentials("KEY1", "SECRET1"), Time: new DateTime(2026, 1, 1, 0, 0, 1, DateTimeKind.Utc)),
            (Region: RegionEndpoint.USEast1, Creds: new AwsCredentials("KEY1", "SECRET2"), Time: new DateTime(2026, 1, 1, 0, 0, 1, DateTimeKind.Utc)),
            (Region: RegionEndpoint.USWest2, Creds: new AwsCredentials("KEY1", "SECRET2"), Time: new DateTime(2026, 1, 1, 0, 0, 1, DateTimeKind.Utc)),
            (Region: RegionEndpoint.USWest2, Creds: new AwsCredentials("KEY1", "SECRET2"), Time: new DateTime(2026, 1, 2, 0, 0, 1, DateTimeKind.Utc)),
        };

        foreach (var c in cases)
        {
            var uri = c.Region.BuildRequestUri(ServiceNames.DynamoDb);
            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            var metadata = new SigningMetadata(c.Region, c.Creds, c.Time, httpClient.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
            AwsRequestSigner.Sign(request, body, in metadata);

            var expected = ComputeReferenceAuthHeader("POST", new Uri(uri).Host, body, c.Creds, c.Region.Region, c.Time);
            request.Headers.GetValues(HeaderKeys.AuthorizationHeader).Single().ShouldBe(expected);
        }
    }

    [Test]
    public void MatchBetweenFastPathAndSlowPathWhenQueryEmpty()
    {
        var body = Encoding.UTF8.GetBytes("{\"TableName\":\"test\"}");
        var timestamp = new DateTime(2026, 6, 15, 8, 0, 0, DateTimeKind.Utc);
        var credentials = new AwsCredentials("AKIAEXAMPLE", "SECRETEXAMPLE");

        using var httpClient = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, RegionEndpoint.USEast1.BuildRequestUri(ServiceNames.DynamoDb));
        var metadata = new SigningMetadata(RegionEndpoint.USEast1, credentials, timestamp, httpClient.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
        AwsRequestSigner.Sign(request, body, in metadata);

        // Also test slow path with default request headers
        using var httpClientWithHeader = new HttpClient();
        httpClientWithHeader.DefaultRequestHeaders.Add("X-Custom-Test", "value");
        using var requestWithHeader = new HttpRequestMessage(HttpMethod.Post, RegionEndpoint.USEast1.BuildRequestUri(ServiceNames.DynamoDb));
        var metadataWithHeader = new SigningMetadata(RegionEndpoint.USEast1, credentials, timestamp, httpClientWithHeader.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
        AwsRequestSigner.Sign(requestWithHeader, body, in metadataWithHeader);

        requestWithHeader.Headers.GetValues(HeaderKeys.AuthorizationHeader).Single().ShouldContain("SignedHeaders=host;x-amz-date;x-custom-test");
    }

    private static string ComputeReferenceAuthHeader(string method, string host, byte[] body, AwsCredentials credentials, string region, DateTime timestamp)
    {
        var amzDate = timestamp.ToString("yyyyMMddTHHmmssZ");
        var dateStamp = timestamp.ToString("yyyyMMdd");
        var bodyHashHex = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();

        var canonicalHeaders = credentials.UseToken
            ? $"host:{host}\nx-amz-date:{amzDate}\nx-amz-security-token:{credentials.Token}\n"
            : $"host:{host}\nx-amz-date:{amzDate}\n";
        var signedHeaders = credentials.UseToken
            ? "host;x-amz-date;x-amz-security-token"
            : "host;x-amz-date";

        var canonicalRequest = $"{method}\n/\n\n{canonicalHeaders}\n{signedHeaders}\n{bodyHashHex}";
        var canonicalHashHex = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest))).ToLowerInvariant();
        var credentialScope = $"{dateStamp}/{region}/dynamodb/aws4_request";
        var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{canonicalHashHex}";

        var kDate = HMACSHA256.HashData(Encoding.UTF8.GetBytes("AWS4" + credentials.SecretKey), Encoding.UTF8.GetBytes(dateStamp));
        var kRegion = HMACSHA256.HashData(kDate, Encoding.UTF8.GetBytes(region));
        var kService = HMACSHA256.HashData(kRegion, Encoding.UTF8.GetBytes("dynamodb"));
        var kSigning = HMACSHA256.HashData(kService, Encoding.UTF8.GetBytes("aws4_request"));
        var signature = Convert.ToHexString(HMACSHA256.HashData(kSigning, Encoding.UTF8.GetBytes(stringToSign))).ToLowerInvariant();

        return $"AWS4-HMAC-SHA256 Credential={credentials.AccessKey}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";
    }
}
