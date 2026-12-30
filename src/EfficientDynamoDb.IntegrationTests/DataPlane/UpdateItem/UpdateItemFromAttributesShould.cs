using EfficientDynamoDb.Attributes;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.IntegrationTests.DataPlane.UpdateItem;

[TestFixture]
public class UpdateItemFromAttributesShould
{
    private const string PartitionKey = "effddb_tests-update_from_attributes-pk";
    private const string SortKey = "effddb_tests-update_from_attributes-sk";

    private DynamoDbContext _context = null!;

    [SetUp]
    public void SetUp() => _context = TestHelper.CreateContext();

    [TearDown]
    public async Task TearDown() => await _context.DeleteItemAsync<Numbers>(PartitionKey, SortKey);

    [Test]
    public async Task CalculateNumbers()
    {
        await _context.PutItemAsync(new Numbers { Ten = 10, Three = 3, Incremented = 20, Decremented = 20, Inserted = 20 });

        await _context.UpdateItem<Numbers>()
            .WithPrimaryKey(PartitionKey, SortKey)
            .On(x => x.Incremented).Increment(x => x.Three)
            .On(x => x.Decremented).Decrement(x => x.Three)
            .On(x => x.Inserted).Insert(-1)
            .On(x => x.Subtracted).AssignSubtraction(x => x.Ten, x => x.Three)
            .On(x => x.MissingIncremented).Increment(100, x => x.Three)
            .On(x => x.MissingDecremented).Decrement(100, x => x.Missing, 1)
            .On(x => x.MissingInserted).Insert(5)
            .ExecuteAsync();

        var item = await GetItemAsync<Numbers>();
        item.Incremented.ShouldBe(23);
        item.Decremented.ShouldBe(17);
        item.Inserted.ShouldBe(19);
        item.Subtracted.ShouldBe(7);
        item.MissingIncremented.ShouldBe(103);
        item.MissingDecremented.ShouldBe(99);
        item.MissingInserted.ShouldBe(5);
    }

    [Test]
    public async Task ConcatenateLists()
    {
        await _context.PutItemAsync(new Lists { First = ["first"], Second = ["second"], Appended = ["target"], Prepended = ["target"] });

        await _context.UpdateItem<Lists>()
            .WithPrimaryKey(PartitionKey, SortKey)
            .On(x => x.Appended).Append(x => x.First)
            .On(x => x.Prepended).Prepend(x => x.First)
            .On(x => x.Concatenated).AssignConcat(x => x.First, x => x.Second)
            .On(x => x.MissingPrepended).Prepend(["target fallback"], x => x.Missing, ["fallback"])
            .ExecuteAsync();

        var item = await GetItemAsync<Lists>();
        item.Appended.ShouldBe(["target", "first"]);
        item.Prepended.ShouldBe(["first", "target"]);
        item.Concatenated.ShouldBe(["first", "second"]);
        item.MissingPrepended.ShouldBe(["fallback", "target fallback"]);
    }

    private async Task<T> GetItemAsync<T>() where T : TestItem
    {
        var item = await _context.GetItem<T>()
            .WithPrimaryKey(PartitionKey, SortKey)
            .WithConsistentRead(true)
            .ToItemAsync();

        return item.ShouldNotBeNull();
    }

    private abstract class TestItem
    {
        [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
        public string Pk { get; set; } = PartitionKey;

        [DynamoDbProperty("sk", DynamoDbAttributeType.SortKey)]
        public string Sk { get; set; } = SortKey;
    }

    [DynamoDbTable(TestHelper.TestTableName)]
    private sealed class Numbers : TestItem
    {
        [DynamoDbProperty("ten")]
        public int? Ten { get; set; }

        [DynamoDbProperty("three")]
        public int? Three { get; set; }

        [DynamoDbProperty("missing")]
        public int? Missing { get; set; }

        [DynamoDbProperty("incremented")]
        public int? Incremented { get; set; }

        [DynamoDbProperty("decremented")]
        public int? Decremented { get; set; }

        [DynamoDbProperty("inserted")]
        public int? Inserted { get; set; }

        [DynamoDbProperty("subtracted")]
        public int? Subtracted { get; set; }

        [DynamoDbProperty("missing_incremented")]
        public int? MissingIncremented { get; set; }

        [DynamoDbProperty("missing_decremented")]
        public int? MissingDecremented { get; set; }

        [DynamoDbProperty("missing_inserted")]
        public int? MissingInserted { get; set; }
    }

    [DynamoDbTable(TestHelper.TestTableName)]
    private sealed class Lists : TestItem
    {
        [DynamoDbProperty("first")]
        public List<string>? First { get; set; }

        [DynamoDbProperty("second")]
        public List<string>? Second { get; set; }

        [DynamoDbProperty("missing")]
        public List<string>? Missing { get; set; }

        [DynamoDbProperty("appended")]
        public List<string>? Appended { get; set; }

        [DynamoDbProperty("prepended")]
        public List<string>? Prepended { get; set; }

        [DynamoDbProperty("concatenated")]
        public List<string>? Concatenated { get; set; }

        [DynamoDbProperty("missing_prepended")]
        public List<string>? MissingPrepended { get; set; }
    }
}
