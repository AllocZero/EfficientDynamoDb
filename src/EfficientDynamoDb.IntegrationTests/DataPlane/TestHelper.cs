using EfficientDynamoDb.Configs;

namespace EfficientDynamoDb.IntegrationTests.DataPlane;

public static class TestHelper
{
    public const string TestTableName = "ddb_test";

    /// <summary>
    /// Creates a context for the configured backend. By default, it's a new in-memory DynamoDB that isn't shared with any other context.
    /// </summary>
    public static DynamoDbContext CreateContext() => new DynamoDbContext(CreateConfig());

    /// <summary>
    /// Creates a config for the configured backend, for tests that need to change it before creating a context.
    /// </summary>
    public static DynamoDbContextConfig CreateConfig()
    {
        var region = GetVariable("EFFDDB_TEST_AWS_REGION") ?? "us-east-1";

        // DynamoDB Local or another compatible endpoint, which accepts any credentials
        if (GetVariable("EFFDDB_TEST_DYNAMODB_ENDPOINT") is { } endpoint)
            return new DynamoDbContextConfig(RegionEndpoint.Create(region, endpoint), DummyCredentials);

        if (GetProductionCredentials() is { } credentials)
            return new DynamoDbContextConfig(RegionEndpoint.Create(region), credentials);

        return new DynamoDbContextConfig(RegionEndpoint.Create(region), DummyCredentials)
        {
            HttpClientFactory = new InMemoryDynamoDb(region)
        };
    }

    private static AwsCredentials DummyCredentials => new("dummy", "dummy");

    private static AwsCredentials? GetProductionCredentials()
    {
        var accessKey = GetVariable("EFFDDB_TEST_AWS_ACCESS_KEY_ID");
        var secretKey = GetVariable("EFFDDB_TEST_AWS_SECRET_ACCESS_KEY");

        if (accessKey is null && secretKey is null)
            return null;

        if (accessKey is null || secretKey is null)
            throw new InvalidOperationException("EFFDDB_TEST_AWS_ACCESS_KEY_ID and EFFDDB_TEST_AWS_SECRET_ACCESS_KEY must both be set when using production DynamoDB.");

        return new AwsCredentials(accessKey, secretKey, GetVariable("EFFDDB_TEST_AWS_SESSION_TOKEN"));
    }

    private static string? GetVariable(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
}
