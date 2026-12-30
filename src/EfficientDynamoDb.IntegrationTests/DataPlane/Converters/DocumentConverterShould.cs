using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.DocumentModel;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.IntegrationTests.DataPlane.Converters;

[TestFixture]
public class DocumentConverterShould
{
    private const string PartitionKey = "effddb_tests-document_converter-pk";
    private const string SortKey = "effddb_tests-document_converter-sk";

    private DynamoDbContext _context = null!;

    [SetUp]
    public void SetUp() => _context = TestHelper.CreateContext();

    [TearDown]
    public async Task TearDown() => await _context.DeleteItemAsync<TestEntity>(PartitionKey, SortKey);

    [Test]
    public async Task RoundTripDocumentProperty()
    {
        await _context.PutItemAsync(new TestEntity
        {
            Document = new Document { ["name"] = "a", ["nested"] = new Document { ["count"] = 1 } }
        });

        var document = (await GetItemAsync()).Document.ShouldNotBeNull();
        document.Count.ShouldBe(2);
        document["name"].AsString().ShouldBe("a");
        document["nested"].AsDocument()["count"].AsNumberAttribute().ToInt().ShouldBe(1);
    }

    [Test]
    public async Task RoundTripEmptyDocumentProperty()
    {
        await _context.PutItemAsync(new TestEntity { Document = new Document() });

        (await GetItemAsync()).Document.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Test]
    public async Task RoundTripCollectionsOfDocuments()
    {
        await _context.PutItemAsync(new TestEntity
        {
            List = [new Document { ["name"] = "first" }, new Document { ["name"] = "second" }],
            Map = new() { ["key"] = new Document { ["name"] = "third" } }
        });

        var item = await GetItemAsync();
        item.List.ShouldNotBeNull().Select(x => x["name"].AsString()).ShouldBe(["first", "second"]);
        item.Map.ShouldNotBeNull()["key"]["name"].AsString().ShouldBe("third");
    }

    [Test]
    public async Task AssignDocumentInUpdate()
    {
        await _context.PutItemAsync(new TestEntity());

        await _context.UpdateItem<TestEntity>()
            .WithPrimaryKey(PartitionKey, SortKey)
            .On(x => x.Document).Assign(new Document { ["name"] = "a" })
            .ExecuteAsync();

        (await GetItemAsync()).Document.ShouldNotBeNull()["name"].AsString().ShouldBe("a");
    }

    private async Task<TestEntity> GetItemAsync()
    {
        var item = await _context.GetItem<TestEntity>()
            .WithPrimaryKey(PartitionKey, SortKey)
            .WithConsistentRead(true)
            .ToItemAsync();

        return item.ShouldNotBeNull();
    }

    [DynamoDbTable(TestHelper.TestTableName)]
    private sealed class TestEntity
    {
        [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
        public string Pk { get; set; } = PartitionKey;

        [DynamoDbProperty("sk", DynamoDbAttributeType.SortKey)]
        public string Sk { get; set; } = SortKey;

        [DynamoDbProperty("document")]
        public Document? Document { get; set; }

        [DynamoDbProperty("list")]
        public List<Document>? List { get; set; }

        [DynamoDbProperty("map")]
        public Dictionary<string, Document>? Map { get; set; }
    }
}
