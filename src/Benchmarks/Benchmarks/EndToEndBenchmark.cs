#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using Benchmarks.Constants;
using Benchmarks.Entities;
using Benchmarks.Mocks;
using Benchmarks.Mocks.Http;
using EfficientDynamoDb;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.Configs.Http;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Extensions;
using EfficientDynamoDb.Internal.Crc;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Operations.GetItem;
using EfficientDynamoDb.Operations.PutItem;
using EfficientDynamoDb.Operations.Query;
using EfficientDynamoDb.Operations.Shared;

namespace Benchmarks
{
    [MemoryDiagnoser]
    public class EndToEndBenchmark
    {
        private DynamoDbContext _context = null!;
        private MixedEntity _entity = null!;
        private Document _entityDocument = null!;
        private MixedEntity[] _batchEntities = null!;

        private byte[] _getItemBytes = null!;
        private string _getItemCrc = null!;

        private byte[] _query10Bytes = null!;
        private string _query10Crc = null!;

        private byte[] _query100Bytes = null!;
        private string _query100Crc = null!;

        private byte[] _batchGet10Bytes = null!;
        private string _batchGet10Crc = null!;

        private byte[] _emptyObjectBytes = null!;
        private string _emptyObjectCrc = null!;

        private byte[] _updateItemBytes = null!;
        private string _updateItemCrc = null!;

        private byte[] _batchWriteBytes = null!;
        private string _batchWriteCrc = null!;

        private byte[] _currentBytes = null!;
        private string _currentCrc = null!;

        [GlobalSetup]
        public void Setup()
        {
            _entity = EntitiesFactory.CreateMixedEntity(1);
            _entityDocument = _entity.ToDocument();
            _batchEntities = Enumerable.Range(0, 10).Select(EntitiesFactory.CreateMixedEntity).ToArray();

            _getItemBytes = CreateGetItemResponse(_entityDocument);
            _getItemCrc = Crc32Algorithm.Compute(_getItemBytes).ToString();

            _query10Bytes = QueryResponseFactory.CreateResponse(i => EntitiesFactory.CreateMixedEntity(i).ToDocument(), 10);
            _query10Crc = Crc32Algorithm.Compute(_query10Bytes).ToString();

            _query100Bytes = QueryResponseFactory.CreateResponse(i => EntitiesFactory.CreateMixedEntity(i).ToDocument(), 100);
            _query100Crc = Crc32Algorithm.Compute(_query100Bytes).ToString();

            _batchGet10Bytes = CreateBatchGetResponse(Tables.TestTable, 10);
            _batchGet10Crc = Crc32Algorithm.Compute(_batchGet10Bytes).ToString();

            _emptyObjectBytes = Encoding.UTF8.GetBytes("{}");
            _emptyObjectCrc = Crc32Algorithm.Compute(_emptyObjectBytes).ToString();

            _updateItemBytes = UpdateItemResponseFactory.CreateResponse(_entityDocument);
            _updateItemCrc = Crc32Algorithm.Compute(_updateItemBytes).ToString();

            _batchWriteBytes = Encoding.UTF8.GetBytes("{\"UnprocessedItems\":{}}");
            _batchWriteCrc = Crc32Algorithm.Compute(_batchWriteBytes).ToString();

            _currentBytes = _emptyObjectBytes;
            _currentCrc = _emptyObjectCrc;

            var httpClient = new HttpClient(new MockHttpClientHandler(CreateResponse));
            _context = new DynamoDbContext(new DynamoDbContextConfig(RegionEndpoint.USEast1, new AwsCredentials("AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY"))
            {
                HttpClientFactory = new DefaultHttpClientFactory(httpClient)
            });
        }

        [Benchmark]
        public async Task<MixedEntity?> GetItemEntity()
        {
            _currentBytes = _getItemBytes;
            _currentCrc = _getItemCrc;
            return await _context.GetItemAsync<MixedEntity, string, string>("pk_0001", "sk_0001").ConfigureAwait(false);
        }

        [Benchmark]
        public async Task<MixedEntity?> GetItemEntityBuilder()
        {
            _currentBytes = _getItemBytes;
            _currentCrc = _getItemCrc;
            return await _context.GetItem<MixedEntity>()
                .WithPrimaryKey("pk_0001", "sk_0001")
                .WithConsistentRead(true)
                .WithProjectedAttributes(x => x.Pk, x => x.Sk, x => x.S, x => x.N)
                .ToItemAsync().ConfigureAwait(false);
        }

        [Benchmark]
        public async Task<GetItemResponse> GetItemLowLevel()
        {
            _currentBytes = _getItemBytes;
            _currentCrc = _getItemCrc;
            return await _context.LowLevel.GetItemAsync(new GetItemRequest
            {
                TableName = Tables.TestTable,
                Key = new PrimaryKey("pk", "pk_0001", "sk", "sk_0001"),
                ConsistentRead = true
            }).ConfigureAwait(false);
        }

        [Benchmark]
        public async Task<int> QueryEntity10()
        {
            _currentBytes = _query10Bytes;
            _currentCrc = _query10Crc;
            var result = await _context.Query<MixedEntity>()
                .WithKeyExpression(Condition<MixedEntity>.On(x => x.Pk).EqualTo("pk_0001"))
                .ToListAsync().ConfigureAwait(false);
            return result.Count;
        }

        [Benchmark]
        public async Task<int> QueryEntity100()
        {
            _currentBytes = _query100Bytes;
            _currentCrc = _query100Crc;
            var result = await _context.Query<MixedEntity>()
                .WithKeyExpression(Condition<MixedEntity>.On(x => x.Pk).EqualTo("pk_0001"))
                .ToListAsync().ConfigureAwait(false);
            return result.Count;
        }

        [Benchmark]
        public async Task<int> QueryEntityWithFilter10()
        {
            _currentBytes = _query10Bytes;
            _currentCrc = _query10Crc;
            var result = await _context.Query<MixedEntity>()
                .WithKeyExpression(Condition<MixedEntity>.On(x => x.Pk).EqualTo("pk_0001") & Condition<MixedEntity>.On(x => x.Sk).BeginsWith("sk_"))
                .WithFilterExpression(Condition<MixedEntity>.On(x => x.N).GreaterThan(5) & Condition<MixedEntity>.On(x => x.B).EqualTo(true))
                .ToListAsync().ConfigureAwait(false);
            return result.Count;
        }

        [Benchmark]
        public async Task<int> QueryLowLevel100()
        {
            _currentBytes = _query100Bytes;
            _currentCrc = _query100Crc;
            var result = await _context.LowLevel.QueryAsync(new QueryRequest
            {
                TableName = Tables.TestTable,
                KeyConditionExpression = "pk = :pk",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    { ":pk", "pk_0001" }
                }
            }).ConfigureAwait(false);
            return result.Items.Count;
        }

        [Benchmark]
        public async Task<int> BatchGetEntity10()
        {
            _currentBytes = _batchGet10Bytes;
            _currentCrc = _batchGet10Crc;
            var items = new EfficientDynamoDb.Operations.BatchGetItem.IBatchGetItemBuilder[10];
            for (var i = 0; i < 10; i++)
                items[i] = Batch.GetItem<MixedEntity>().WithPrimaryKey($"pk_{i:0000}", $"sk_{i:0000}");

            var result = await _context.BatchGet()
                .WithItems(items)
                .ToListAsync<MixedEntity>().ConfigureAwait(false);
            return result.Count;
        }

        [Benchmark]
        public async Task PutItemEntity()
        {
            _currentBytes = _emptyObjectBytes;
            _currentCrc = _emptyObjectCrc;
            await _context.PutItemAsync(_entity).ConfigureAwait(false);
        }

        [Benchmark]
        public async Task<PutItemResponse> PutItemLowLevel()
        {
            _currentBytes = _emptyObjectBytes;
            _currentCrc = _emptyObjectCrc;
            return await _context.LowLevel.PutItemAsync(new PutItemRequest
            {
                TableName = Tables.TestTable,
                Item = _entityDocument
            }).ConfigureAwait(false);
        }

        [Benchmark]
        public async Task UpdateItemEntity()
        {
            _currentBytes = _emptyObjectBytes;
            _currentCrc = _emptyObjectCrc;
            await _context.UpdateItem<MixedEntity>()
                .WithPrimaryKey("pk_0001", "sk_0001")
                .On(x => x.S).Assign("updated_value")
                .On(x => x.N).Increment(1)
                .WithCondition(Condition<MixedEntity>.On(x => x.B).EqualTo(true))
                .ExecuteAsync().ConfigureAwait(false);
        }

        [Benchmark]
        public async Task SaveEntity()
        {
            _currentBytes = _updateItemBytes;
            _currentCrc = _updateItemCrc;
            await _context.SaveAsync(_entity).ConfigureAwait(false);
        }

        [Benchmark]
        public async Task DeleteItemEntity()
        {
            _currentBytes = _emptyObjectBytes;
            _currentCrc = _emptyObjectCrc;
            await _context.DeleteItem<MixedEntity>()
                .WithPrimaryKey("pk_0001", "sk_0001")
                .ExecuteAsync().ConfigureAwait(false);
        }

        [Benchmark]
        public async Task BatchWriteEntity10()
        {
            _currentBytes = _batchWriteBytes;
            _currentCrc = _batchWriteCrc;
            var items = new EfficientDynamoDb.Operations.BatchWriteItem.IBatchWriteBuilder[10];
            for (var i = 0; i < 10; i++)
                items[i] = Batch.PutItem(_batchEntities[i]);

            await _context.BatchWrite()
                .WithItems(items)
                .ExecuteAsync().ConfigureAwait(false);
        }

        private HttpResponseMessage CreateResponse(HttpRequestMessage request)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(_currentBytes)
            };
            response.Headers.TryAddWithoutValidation("x-amz-crc32", _currentCrc);
            return response;
        }

        private static byte[] CreateGetItemResponse(Document entity)
        {
            using var stream = new MemoryStream();
            using var writer = new Utf8JsonWriter(stream);
            writer.WriteStartObject();
            writer.WritePropertyName("Item");
            writer.WriteAttributesDictionary(entity);
            writer.WriteEndObject();
            writer.Flush();
            return stream.ToArray();
        }

        private static byte[] CreateBatchGetResponse(string tableName, int count)
        {
            using var stream = new MemoryStream();
            using var writer = new Utf8JsonWriter(stream);
            writer.WriteStartObject();
            writer.WritePropertyName("Responses");
            writer.WriteStartObject();
            writer.WritePropertyName(tableName);
            writer.WriteStartArray();
            for (var i = 0; i < count; i++)
                writer.WriteAttributesDictionary(EntitiesFactory.CreateMixedEntity(i).ToDocument());
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.Flush();
            return stream.ToArray();
        }
    }
}
