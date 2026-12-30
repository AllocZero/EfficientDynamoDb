using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Operations.UpdateItem;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.IntegrationTests.DataPlane.UpdateItem;

[TestFixture]
public class UpdateItemExpressionShould
{
    private const string PartitionKey = "effddb_tests-update_expression-pk";
    private const string SortKey = "effddb_tests-update_expression-sk";

    private DynamoDbContext _context = null!;

    [SetUp]
    public async Task SetUp()
    {
        _context = TestHelper.CreateContext();
        await _context.PutItemAsync(new TestProfile());
    }

    [TearDown]
    public async Task TearDown() => await _context.DeleteItemAsync<TestProfile>(PartitionKey, SortKey);

    [Test]
    public async Task UpdateElementByIndex()
    {
        var intIndex = 1;
        short shortIndex = 2;

        await Update()
            .On(x => x.List[0]).Assign("literal")
            .On(x => x.List[intIndex]).Assign("int")
            .On(x => x.List[shortIndex]).Assign("short")
            .On(x => x.Array[intIndex]).Assign("array")
            .ExecuteAsync();

        var item = await GetItemAsync();
        item.List.ShouldBe(["literal", "int", "short"]);
        item.Array.ShouldBe(["a", "array"]);
    }

    [Test]
    public async Task ThrowWhenCapturedVariableIsUsedAsAttribute()
    {
        var name = "value";

        await ShouldThrowBeforeSendingAsync(Update().On(x => x.Name).Assign(x => name));
    }

    [Test]
    public async Task ThrowWhenCapturedVariableIsUsedInCondition()
    {
        var name = "value";

        await ShouldThrowBeforeSendingAsync(Update()
            .WithCondition(Condition<TestProfile>.On(x => x.Name).EqualTo(x => name))
            .On(x => x.Map["key"]).Assign("new"));
    }

    [Test]
    public async Task ThrowWhenDocumentIsIndexedByKey()
    {
        var key = "key";

        await ShouldThrowBeforeSendingAsync(Update().On(x => x.Document![key]).Remove());
    }

    [Test]
    public async Task ThrowWhenDictionaryKeyIsReturnedByMethod() =>
        await ShouldThrowBeforeSendingAsync(Update().On(x => x.Map[GetKey()]).Assign("new"));

    private static string GetKey() => "key";

    private async Task ShouldThrowBeforeSendingAsync(IUpdateEntityRequestBuilder<TestProfile> update)
    {
        var exception = await Should.ThrowAsync<DdbException>(async () => await update.ExecuteAsync());

        // DynamoDB errors are derived exceptions, so this type means that the request wasn't sent
        exception.ShouldBeOfType<DdbException>();

        var item = await GetItemAsync();
        item.Name.ShouldBe("name");
        item.Map["key"].ShouldBe("old");
    }

    private IUpdateEntityRequestBuilder<TestProfile> Update() => _context.UpdateItem<TestProfile>().WithPrimaryKey(PartitionKey, SortKey);

    private async Task<TestProfile> GetItemAsync()
    {
        var item = await _context.GetItem<TestProfile>()
            .WithPrimaryKey(PartitionKey, SortKey)
            .WithConsistentRead(true)
            .ToItemAsync();

        return item.ShouldNotBeNull();
    }

    [DynamoDbTable(TestHelper.TestTableName)]
    private sealed class TestProfile
    {
        [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
        public string Pk { get; set; } = PartitionKey;

        [DynamoDbProperty("sk", DynamoDbAttributeType.SortKey)]
        public string Sk { get; set; } = SortKey;

        [DynamoDbProperty("name")]
        public string Name { get; set; } = "name";

        [DynamoDbProperty("list")]
        public List<string> List { get; set; } = ["a", "b", "c"];

        [DynamoDbProperty("array")]
        public string[] Array { get; set; } = ["a", "b"];

        [DynamoDbProperty("map")]
        public Dictionary<string, string> Map { get; set; } = new() { ["key"] = "old" };

        [DynamoDbProperty("document")]
        public Document? Document { get; set; }
    }
}
