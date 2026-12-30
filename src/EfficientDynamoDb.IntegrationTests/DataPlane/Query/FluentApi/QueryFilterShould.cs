using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.FluentCondition.Core;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.IntegrationTests.DataPlane.Query.FluentApi;

[TestFixture]
public class QueryFilterShould
{
    private const string PartitionKey = "effddb_tests-query_filter-pk";

    private DynamoDbContext _context = null!;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _context = TestHelper.CreateContext();

        await _context.PutItemAsync(new TestItem { SortKey = "sk-1", Text = "full text", Part = "text" });
        await _context.PutItemAsync(new TestItem { SortKey = "sk-2", Text = "full text", Part = "missing" });
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        await _context.DeleteItemAsync<TestItem>(PartitionKey, "sk-1");
        await _context.DeleteItemAsync<TestItem>(PartitionKey, "sk-2");
    }

    [Test]
    public async Task FilterByAttributeThatContainsOtherAttribute() =>
        (await QuerySortKeysAsync(x => x.On(y => y.Text).Contains(y => y.Part))).ShouldBe(["sk-1"]);

    private async Task<string[]> QuerySortKeysAsync(Func<EntityFilter<TestItem>, FilterBase> filter)
    {
        var items = await _context.Query<TestItem>()
            .WithKeyExpression(x => x.On(y => y.Pk).EqualTo(PartitionKey))
            .WithFilterExpression(filter)
            .WithConsistentRead(true)
            .ToListAsync();

        return items.Select(x => x.SortKey).ToArray();
    }

    [DynamoDbTable(TestHelper.TestTableName)]
    private sealed class TestItem
    {
        [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
        public string Pk { get; set; } = PartitionKey;

        [DynamoDbProperty("sk", DynamoDbAttributeType.SortKey)]
        public string SortKey { get; set; } = "";

        [DynamoDbProperty("text")]
        public string Text { get; set; } = "";

        [DynamoDbProperty("part")]
        public string Part { get; set; } = "";
    }
}
