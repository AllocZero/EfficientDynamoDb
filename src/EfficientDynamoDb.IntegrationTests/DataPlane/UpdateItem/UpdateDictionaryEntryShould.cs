using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.Operations.UpdateItem;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.IntegrationTests.DataPlane.UpdateItem;

[TestFixture]
public class UpdateDictionaryEntryShould
{
    private const string PartitionKey = "effddb_tests-update_dictionary_entry-pk";
    private const string SortKey = "effddb_tests-update_dictionary_entry-sk";

    private DynamoDbContext _context = null!;

    [SetUp]
    public void SetUp() => _context = TestHelper.CreateContext();

    [TearDown]
    public async Task TearDown() => await _context.DeleteItemAsync<TestSettings>(PartitionKey, SortKey);

    [TestCase("theme")]
    [TestCase("user-1")]
    [TestCase("a.b")]
    [TestCase("a = b, c")]
    public async Task UpdateOnlyEntryWithStringKey(string key)
    {
        await _context.PutItemAsync(new TestSettings { ByString = { [key] = "old", ["other"] = "other" } });

        await Update().On(x => x.ByString[key]).Assign("new").ExecuteAsync();

        (await GetItemAsync()).ByString.ShouldBe(new Dictionary<string, string> { [key] = "new", ["other"] = "other" }, ignoreOrder: true);
    }

    [Test]
    public async Task UpdateEntryWithGuidKey()
    {
        var key = Guid.NewGuid();
        await _context.PutItemAsync(new TestSettings { ByGuid = { [key] = "old" } });

        await Update().On(x => x.ByGuid[key]).Assign("new").ExecuteAsync();

        (await GetItemAsync()).ByGuid.ShouldBe(new Dictionary<Guid, string> { [key] = "new" });
    }

    [Test]
    public async Task UpdateEntryWithEnumKey()
    {
        var key = DayOfWeek.Friday;
        await _context.PutItemAsync(new TestSettings { ByEnum = { [key] = "old" } });

        await Update().On(x => x.ByEnum[key]).Assign("new").ExecuteAsync();

        (await GetItemAsync()).ByEnum.ShouldBe(new Dictionary<DayOfWeek, string> { [key] = "new" });
    }

    [Test]
    public async Task UpdateEntryWithDateTimeKey()
    {
        var key = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        await _context.PutItemAsync(new TestSettings { ByDateTime = { [key] = "old" } });

        await Update().On(x => x.ByDateTime[key]).Assign("new").ExecuteAsync();

        (await GetItemAsync()).ByDateTime.ShouldBe(new Dictionary<DateTime, string> { [key] = "new" });
    }

    [Test]
    [SetCulture("de-DE")]
    public async Task UpdateEntryWithNumberKeyInAnyCulture()
    {
        var key = 1.5;
        await _context.PutItemAsync(new TestSettings { ByDouble = { [key] = "old" } });

        await Update().On(x => x.ByDouble[key]).Assign("new").ExecuteAsync();

        (await GetItemAsync()).ByDouble.ShouldBe(new Dictionary<double, string> { [key] = "new" });
    }

    [Test]
    public async Task UpdateEntryWithLongKeyUsingIntVariable()
    {
        var key = 7;
        await _context.PutItemAsync(new TestSettings { ByLong = { [key] = "old" } });

        await Update().On(x => x.ByLong[key]).Assign("new").ExecuteAsync();

        (await GetItemAsync()).ByLong.ShouldBe(new Dictionary<long, string> { [key] = "new" });
    }

    [Test]
    public async Task UpdateNestedPropertyOfEntry()
    {
        var key = "user-1";
        await _context.PutItemAsync(new TestSettings { Nested = { [key] = new NestedSettings { Theme = "old", Language = "en" } } });

        await Update().On(x => x.Nested[key].Theme).Assign("new").ExecuteAsync();

        var entry = (await GetItemAsync()).Nested.ShouldHaveSingleItem();
        entry.Key.ShouldBe(key);
        entry.Value.Theme.ShouldBe("new");
        entry.Value.Language.ShouldBe("en");
    }

    [Test]
    public async Task RemoveEntry()
    {
        var key = "a.b";
        await _context.PutItemAsync(new TestSettings { ByString = { [key] = "old", ["other"] = "other" } });

        await Update().On(x => x.ByString[key]).Remove().ExecuteAsync();

        (await GetItemAsync()).ByString.ShouldBe(new Dictionary<string, string> { ["other"] = "other" });
    }

    [Test]
    public async Task UseDictionaryEntryInConditionAndProjection()
    {
        var key = "user-1";
        await _context.PutItemAsync(new TestSettings { ByString = { [key] = "old", ["other"] = "other" } });

        await Update()
            .WithCondition(Condition<TestSettings>.On(x => x.ByString[key]).EqualTo("old"))
            .On(x => x.ByString[key]).Assign("new")
            .ExecuteAsync();

        var item = await _context.GetItem<TestSettings>()
            .WithPrimaryKey(PartitionKey, SortKey)
            .WithConsistentRead(true)
            .WithProjectedAttributes(x => x.ByString[key])
            .ToItemAsync();

        item.ShouldNotBeNull();
        item.ByString.ShouldBe(new Dictionary<string, string> { [key] = "new" });
    }

    private IUpdateEntityRequestBuilder<TestSettings> Update() => _context.UpdateItem<TestSettings>().WithPrimaryKey(PartitionKey, SortKey);

    private async Task<TestSettings> GetItemAsync()
    {
        var item = await _context.GetItem<TestSettings>()
            .WithPrimaryKey(PartitionKey, SortKey)
            .WithConsistentRead(true)
            .ToItemAsync();

        return item.ShouldNotBeNull();
    }

    [DynamoDbTable(TestHelper.TestTableName)]
    private sealed class TestSettings
    {
        [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
        public string Pk { get; set; } = PartitionKey;

        [DynamoDbProperty("sk", DynamoDbAttributeType.SortKey)]
        public string Sk { get; set; } = SortKey;

        [DynamoDbProperty("by_string")]
        public Dictionary<string, string> ByString { get; set; } = new();

        [DynamoDbProperty("by_guid")]
        public Dictionary<Guid, string> ByGuid { get; set; } = new();

        [DynamoDbProperty("by_enum")]
        public Dictionary<DayOfWeek, string> ByEnum { get; set; } = new();

        [DynamoDbProperty("by_date_time")]
        public Dictionary<DateTime, string> ByDateTime { get; set; } = new();

        [DynamoDbProperty("by_double")]
        public Dictionary<double, string> ByDouble { get; set; } = new();

        [DynamoDbProperty("by_long")]
        public Dictionary<long, string> ByLong { get; set; } = new();

        [DynamoDbProperty("nested")]
        public Dictionary<string, NestedSettings> Nested { get; set; } = new();
    }

    private sealed class NestedSettings
    {
        [DynamoDbProperty("theme")]
        public string Theme { get; set; } = "";

        [DynamoDbProperty("language")]
        public string Language { get; set; } = "";
    }
}
