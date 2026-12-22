#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using Benchmarks.Constants;
using Benchmarks.Entities;
using Benchmarks.Mocks;
using EfficientDynamoDb;
using EfficientDynamoDb.Configs;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Converters.Json;
using EfficientDynamoDb.Internal.Crc;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Internal.Metadata;
using EfficientDynamoDb.Internal.Operations.BatchWriteItem;
using EfficientDynamoDb.Internal.Operations.GetItem;
using EfficientDynamoDb.Internal.Operations.PutItem;
using EfficientDynamoDb.Internal.Operations.Query;
using EfficientDynamoDb.Internal.Operations.UpdateItem;
using EfficientDynamoDb.Internal.Reader;
using EfficientDynamoDb.Internal.Signing;
using EfficientDynamoDb.Operations.BatchWriteItem;
using EfficientDynamoDb.Operations.GetItem;
using EfficientDynamoDb.Operations.Query;
using EfficientDynamoDb.Operations.Shared;
using Microsoft.IO;

namespace Benchmarks
{
    [MemoryDiagnoser]
    public class PipelineStagesBenchmark
    {
        private DynamoDbContext _context = null!;
        private MixedEntity _entity = null!;
        private MixedEntity[] _batchEntities = null!;

        private HttpClient _httpClient = null!;
        private HttpRequestMessage _smallSignRequest = null!;
        private RecyclableMemoryStream _smallSignStream = null!;
        private HttpRequestMessage _mediumSignRequest = null!;
        private RecyclableMemoryStream _mediumSignStream = null!;
        private AwsCredentials _credentials = null!;
        private AwsCredentials _tokenCredentials = null!;
        private DateTime _signTime;

        private byte[] _getItemResponseBytes = null!;
        private byte[] _query100ResponseBytes = null!;
        private DdbClassInfo _mixedEntityClassInfo = null!;
        private DdbClassInfo _getItemProjectionClassInfo = null!;
        private DdbClassInfo _queryProjectionClassInfo = null!;
        private byte[] _crcBuffer = null!;

        [GlobalSetup]
        public async Task SetupAsync()
        {
            _context = new DynamoDbContext(new DynamoDbContextConfig(RegionEndpoint.USEast1, new AwsCredentials("AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY")));
            _entity = EntitiesFactory.CreateMixedEntity(1);
            _batchEntities = Enumerable.Range(0, 10).Select(EntitiesFactory.CreateMixedEntity).ToArray();

            _httpClient = new HttpClient();
            _credentials = new AwsCredentials("AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY");
            _tokenCredentials = new AwsCredentials("AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "FwoGZXIvYXdzEBYaDExampleSessionTokenValueForBenchmarkingPurposes1234567890");
            _signTime = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

            // Small signing payload (GetItem)
            var getItemRequest = new GetItemRequest
            {
                Key = new PrimaryKey("pk", "pk_0001", "sk", "sk_0001"),
                ConsistentRead = true,
                TableName = Tables.TestTable
            };
            var smallContent = new GetItemHttpContent(getItemRequest, null, "pk", "sk");
            _smallSignRequest = new HttpRequestMessage(HttpMethod.Post, RegionEndpoint.USEast1.BuildRequestUri(ServiceNames.DynamoDb))
            {
                Content = smallContent
            };
            _smallSignStream = (RecyclableMemoryStream) await smallContent.ReadAsStreamAsync().ConfigureAwait(false);

            // Medium signing payload (BatchWrite 10 items)
            var batchItems = _batchEntities.Select(Batch.PutItem).ToArray();
            var batchNode = new BatchItemsNode<IBatchWriteBuilder>(batchItems, null);
            var mediumContent = new BatchWriteItemHighLevelHttpContent(_context, batchNode, null);
            _mediumSignRequest = new HttpRequestMessage(HttpMethod.Post, RegionEndpoint.USEast1.BuildRequestUri(ServiceNames.DynamoDb))
            {
                Content = mediumContent
            };
            _mediumSignStream = (RecyclableMemoryStream) await mediumContent.ReadAsStreamAsync().ConfigureAwait(false);

            // Response payloads
            using (var ms = new MemoryStream())
            using (var writer = new Utf8JsonWriter(ms))
            {
                writer.WriteStartObject();
                writer.WritePropertyName("Item");
                writer.WriteAttributesDictionary(_entity.ToDocument());
                writer.WriteEndObject();
                writer.Flush();
                _getItemResponseBytes = ms.ToArray();
            }

            _query100ResponseBytes = QueryResponseFactory.CreateResponse(i => EntitiesFactory.CreateMixedEntity(i).ToDocument(), 100);
            _mixedEntityClassInfo = _context.Config.Metadata.GetOrAddClassInfo(typeof(MixedEntity));
            _getItemProjectionClassInfo = _context.Config.Metadata.GetOrAddClassInfo(typeof(GetItemEntityProjection<MixedEntity>), typeof(JsonObjectDdbConverter<GetItemEntityProjection<MixedEntity>>));
            _queryProjectionClassInfo = _context.Config.Metadata.GetOrAddClassInfo(typeof(QueryEntityResponseProjection<MixedEntity>), typeof(JsonObjectDdbConverter<QueryEntityResponseProjection<MixedEntity>>));

            _crcBuffer = new byte[64 * 1024];
            new Random(42).NextBytes(_crcBuffer);
        }

        // --- Stage 1: Request Building & Serialization ---

        [Benchmark]
        public async Task<long> SerializePutItemEntity()
        {
            var node = new ItemNode(_entity, _mixedEntityClassInfo, null);
            using var content = new PutItemHighLevelHttpContent(_context, node);
            var stream = await content.ReadAsStreamAsync().ConfigureAwait(false);
            return stream.Length;
        }

        [Benchmark]
        public async Task<long> SerializeQueryEntityWithFilter()
        {
            BuilderNode node = new KeyExpressionNode(
                Condition<MixedEntity>.On(x => x.Pk).EqualTo("pk_0001") & Condition<MixedEntity>.On(x => x.Sk).BeginsWith("sk_"),
                null);
            node = new FilterExpressionNode(
                Condition<MixedEntity>.On(x => x.N).GreaterThan(5) & Condition<MixedEntity>.On(x => x.B).EqualTo(true),
                node);
            using var content = new QueryHighLevelHttpContent(_context, Tables.TestTable, node);
            var stream = await content.ReadAsStreamAsync().ConfigureAwait(false);
            return stream.Length;
        }

        [Benchmark]
        public async Task<long> SerializeSaveEntity()
        {
            using var content = new UpdateItemSaveHttpContent<MixedEntity>(_context.Config, _entity);
            var stream = await content.ReadAsStreamAsync().ConfigureAwait(false);
            return stream.Length;
        }

        [Benchmark]
        public async Task<long> SerializeBatchWrite10()
        {
            var items = new IBatchWriteBuilder[10];
            for (var i = 0; i < 10; i++)
                items[i] = Batch.PutItem(_batchEntities[i]);

            var node = new BatchItemsNode<IBatchWriteBuilder>(items, null);
            using var content = new BatchWriteItemHighLevelHttpContent(_context, node, null);
            var stream = await content.ReadAsStreamAsync().ConfigureAwait(false);
            return stream.Length;
        }

        // --- Stage 2: Request Signing ---

        [Benchmark]
        public HttpRequestMessage SignSmallRequest()
        {
            _smallSignStream.Position = 0;
            CleanupHeaders(_smallSignRequest);
            var meta = new SigningMetadata(RegionEndpoint.USEast1, _credentials, _signTime, _httpClient.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
            AwsRequestSigner.Sign(_smallSignRequest, _smallSignStream, in meta);
            return _smallSignRequest;
        }

        [Benchmark]
        public HttpRequestMessage SignSmallRequestWithToken()
        {
            _smallSignStream.Position = 0;
            CleanupHeaders(_smallSignRequest);
            var meta = new SigningMetadata(RegionEndpoint.USEast1, _tokenCredentials, _signTime, _httpClient.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
            AwsRequestSigner.Sign(_smallSignRequest, _smallSignStream, in meta);
            return _smallSignRequest;
        }

        [Benchmark]
        public HttpRequestMessage SignMediumRequest()
        {
            _mediumSignStream.Position = 0;
            CleanupHeaders(_mediumSignRequest);
            var meta = new SigningMetadata(RegionEndpoint.USEast1, _credentials, _signTime, _httpClient.DefaultRequestHeaders, null, ServiceNames.DynamoDb);
            AwsRequestSigner.Sign(_mediumSignRequest, _mediumSignStream, in meta);
            return _mediumSignRequest;
        }

        // --- Stage 3: Response Parsing & Deserialization (with CRC) ---

        [Benchmark]
        public async Task<MixedEntity?> DeserializeGetItemEntity()
        {
            using var ms = new MemoryStream(_getItemResponseBytes, writable: false);
            var result = await EntityDdbJsonReader.ReadAsync<GetItemEntityProjection<MixedEntity>>(ms, _getItemProjectionClassInfo, _context.Config.Metadata, true).ConfigureAwait(false);
            return result.Value!.Item;
        }

        [Benchmark]
        public async Task<int> DeserializeQueryEntity100()
        {
            using var ms = new MemoryStream(_query100ResponseBytes, writable: false);
            var result = await EntityDdbJsonReader.ReadAsync<QueryEntityResponseProjection<MixedEntity>>(ms, _queryProjectionClassInfo, _context.Config.Metadata, true).ConfigureAwait(false);
            return result.Value!.Items.Count;
        }

        [Benchmark]
        public async Task<int> DeserializeQueryDocument100()
        {
            using var ms = new MemoryStream(_query100ResponseBytes, writable: false);
            var result = await DdbJsonReader.ReadAsync(ms, QueryParsingOptions.Instance, true).ConfigureAwait(false);
            return result.Value!["Items"].AsListAttribute().Items.Count;
        }

        [Benchmark]
        public uint Crc32Compute64KB()
        {
            return Crc32Algorithm.Append(0, _crcBuffer);
        }

        private static void CleanupHeaders(HttpRequestMessage request)
        {
            request.Headers.Remove(HeaderKeys.XAmzDateHeader);
            request.Headers.Remove(HeaderKeys.XAmzSecurityTokenHeader);
            request.Headers.Remove(HeaderKeys.HostHeader);
            request.Headers.Remove(HeaderKeys.AuthorizationHeader);
        }
    }
}
