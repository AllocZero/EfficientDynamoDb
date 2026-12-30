using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.DocumentModel;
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

        await _context.PutItemAsync(new TestItem { SortKey = "sk-1", Text = "full text", Part = "text", List = ["first"], Array = [1, 2], Items = [new NestedItem { Name = "first" }] });
        await _context.PutItemAsync(new TestItem { SortKey = "sk-2", Text = "full text", Part = "missing", List = ["second"], Array = [2, 3], Items = [new NestedItem { Name = "second" }] });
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

    [Test]
    public async Task FilterByListElement()
    {
        (await QuerySortKeysAsync(x => x.On(y => y.List).Contains("first"))).ShouldBe(["sk-1"]);
        (await QuerySortKeysAsync(x => x.On(y => y.Array).Contains(2))).ShouldBe(["sk-1", "sk-2"]);
        (await QuerySortKeysAsync(x => x.On(y => y.Array).Contains(3))).ShouldBe(["sk-2"]);
        (await QuerySortKeysAsync(x => x.On(y => y.Items).Contains(new NestedItem { Name = "second" }))).ShouldBe(["sk-2"]);
        (await QuerySortKeysAsync(x => x.On(y => y.List).Contains("missing"))).ShouldBeEmpty();
    }

    [Test]
    public async Task FilterByAttributeType()
    {
        var sortKeys = await QuerySortKeysAsync(x => Joiner.And(
            x.On(y => y.Text).OfType(AttributeType.String),
            x.On(y => y.Number).OfType(AttributeType.Number),
            x.On(y => y.Bool).OfType(AttributeType.Bool),
            x.On(y => y.Map).OfType(AttributeType.Map),
            x.On(y => y.List).OfType(AttributeType.List),
            x.On(y => y.StringSet).OfType(AttributeType.StringSet),
            x.On(y => y.NumberSet).OfType(AttributeType.NumberSet),
            x.On(y => y.Binary).OfType(AttributeType.Binary)));

        sortKeys.ShouldBe(["sk-1", "sk-2"]);
    }

    [Test]
    public async Task SkipItemsWithDifferentAttributeType() =>
        (await QuerySortKeysAsync(x => x.On(y => y.Text).OfType(AttributeType.Number))).ShouldBeEmpty();

    [Test]
    public async Task FilterBySizeOfAttributeAndValue()
    {
        // Number is 5, Text has 9 characters, List has 1 element, and Part has 4 characters in the first item and 7 in the second one
        (await QuerySortKeysAsync(x => x.On(y => y.Number).BetweenSizeOfAndValue(y => y.Part, 9))).ShouldBe(["sk-1"]);
        (await QuerySortKeysAsync(x => x.On(y => y.Number).BetweenValueAndSizeOf(1, y => y.Part))).ShouldBe(["sk-2"]);
        (await QuerySortKeysAsync(x => x.OnSizeOf(y => y.Part).BetweenSizeOfAndValue(y => y.List, 5))).ShouldBe(["sk-1"]);
        (await QuerySortKeysAsync(x => x.OnSizeOf(y => y.Part).BetweenValueAndSizeOf(5, y => y.Text))).ShouldBe(["sk-2"]);
    }

    [Test]
    public async Task FilterBySizeOfAttribute()
    {
        // Number is 5, NumberSet contains 4, and Part has 4 characters in the first item and 7 in the second one
        (await QuerySortKeysAsync(x => x.On(y => y.Number).GreaterThanSizeOf(y => y.Part))).ShouldBe(["sk-1"]);
        (await QuerySortKeysAsync(x => x.On(y => y.NumberSet).ContainsSizeOf(y => y.Part))).ShouldBe(["sk-1"]);
        (await QuerySortKeysAsync(x => x.OnSizeOf(y => y.Part).EqualTo(4))).ShouldBe(["sk-1"]);
        (await QuerySortKeysAsync(x => x.OnSizeOf(y => y.Part).GreaterThan(y => y.Number))).ShouldBe(["sk-2"]);
        (await QuerySortKeysAsync(x => x.OnSizeOf(y => y.Part).In(1, 7))).ShouldBe(["sk-2"]);
    }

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

        [DynamoDbProperty("number")]
        public int Number { get; set; } = 5;

        [DynamoDbProperty("bool")]
        public bool Bool { get; set; } = true;

        [DynamoDbProperty("map")]
        public Dictionary<string, string> Map { get; set; } = new() { ["key"] = "value" };

        [DynamoDbProperty("list")]
        public List<string> List { get; set; } = ["value"];

        [DynamoDbProperty("array")]
        public int[] Array { get; set; } = [];

        [DynamoDbProperty("items")]
        public List<NestedItem> Items { get; set; } = [];

        [DynamoDbProperty("string_set")]
        public HashSet<string> StringSet { get; set; } = ["value"];

        [DynamoDbProperty("number_set")]
        public HashSet<int> NumberSet { get; set; } = [4];

        [DynamoDbProperty("binary")]
        public byte[] Binary { get; set; } = [1, 2, 3];
    }

    private sealed class NestedItem
    {
        [DynamoDbProperty("name")]
        public string Name { get; set; } = "";
    }
}
