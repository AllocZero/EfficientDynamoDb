using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading.Tasks;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Internal.Metadata;
using EfficientDynamoDb.Internal.Operations.Shared;
using EfficientDynamoDb.Operations.BatchWriteItem;
using EfficientDynamoDb.Operations.Query;

namespace EfficientDynamoDb.Internal.Operations.BatchWriteItem
{
    internal sealed class BatchWriteItemHighLevelHttpContent : BatchItemHttpContent
    {
        private const int OperationsLimit = 25;

        private readonly BuilderNode _node;
        private readonly string? _tableNamePrefix;
        private readonly DynamoDbContext _context;

        public BatchWriteItemHighLevelHttpContent(DynamoDbContext context, BuilderNode node, string? tableNamePrefix) : base("DynamoDB_20120810.BatchWriteItem")
        {
            _node = node;
            _tableNamePrefix = tableNamePrefix;
            _context = context;
        }

        protected override async ValueTask WriteDataAsync(DdbWriter ddbWriter)
        {
            ddbWriter.JsonWriter.WriteStartObject();

            var currentNode = _node;
            var writeState = 0;

            while (currentNode != null)
            {
                if (currentNode.Type == BuilderNodeType.BatchItems)
                    await WriteRequestItemsAsync(ddbWriter, (BatchItemsNode<IBatchWriteBuilder>) currentNode).ConfigureAwait(false);
                else
                    currentNode.WriteValue(in ddbWriter, ref writeState);

                currentNode = currentNode.Next;
            }

            ddbWriter.JsonWriter.WriteEndObject();
        }

        private async ValueTask WriteRequestItemsAsync(DdbWriter ddbWriter, BatchItemsNode<IBatchWriteBuilder> node)
        {
            ddbWriter.JsonWriter.WritePropertyName(DdbEncodedNames.RequestItems);
            ddbWriter.JsonWriter.WriteStartObject();

            var operationsCount = 0;
            var sortedBuilders = ArrayPool<(DdbClassInfo ClassInfo, IBatchWriteBuilder Builder)>.Shared.Rent(OperationsLimit);

            try
            {
                string? firstTable = null;
                var needsSort = false;

                foreach (var item in node.Value)
                {
                    if (operationsCount == OperationsLimit)
                        throw new DdbException($"Batch write item request can't contain more than {OperationsLimit} operations.");

                    var classInfo = _context.Config.Metadata.GetOrAddClassInfo(item.GetEntityType());
                    var tableName = item.TableName ?? classInfo.TableName;
                    if (operationsCount == 0)
                        firstTable = tableName;
                    else if (!needsSort && !string.Equals(firstTable, tableName, StringComparison.Ordinal))
                        needsSort = true;

                    sortedBuilders[operationsCount++] = (classInfo, item);
                }

                if (operationsCount != 0)
                    await WriteOperationsAsync(ddbWriter, sortedBuilders, operationsCount, needsSort).ConfigureAwait(false);
            }
            finally
            {
                sortedBuilders.AsSpan(0, operationsCount).Clear();
                ArrayPool<(DdbClassInfo ClassInfo, IBatchWriteBuilder Builder)>.Shared.Return(sortedBuilders);
            }

            ddbWriter.JsonWriter.WriteEndObject();
        }

        private async ValueTask WriteOperationsAsync(DdbWriter ddbWriter, (DdbClassInfo ClassInfo, IBatchWriteBuilder Builder)[] sortedBuilders, int operationsCount, bool needsSort)
        {
            var writer = ddbWriter.JsonWriter;

            if (needsSort)
                sortedBuilders.AsSpan(0, operationsCount).Sort(default(BatchWriteNodeComparer));

            string? currentTable = null;
            for (var i = 0; i < operationsCount; i++)
            {
                var (classInfo, builder) = sortedBuilders[i];
                var tableName = builder.TableName ?? classInfo.TableName;
                if (currentTable != tableName)
                {
                    if (i != 0)
                        writer.WriteEndArray();

                    WriteTableNameAsKey(writer, _tableNamePrefix, tableName!);
                    writer.WriteStartArray();

                    currentTable = tableName;
                }

                switch (builder.NodeType)
                {
                    case BuilderNodeType.Item:
                    {
                        writer.WriteStartObject();
                        writer.WritePropertyName(DdbEncodedNames.PutRequest);
                        writer.WriteStartObject();

                        writer.WritePropertyName(DdbEncodedNames.Item);

                        await ddbWriter.WriteEntityAsync(classInfo, ((BatchPutItemBuilder) builder).Entity).ConfigureAwait(false);

                        writer.WriteEndObject();
                        writer.WriteEndObject();

                        break;
                    }
                    case BuilderNodeType.PrimaryKey:
                    {
                        writer.WriteStartObject();
                        writer.WritePropertyName(DdbEncodedNames.DeleteRequest);
                        writer.WriteStartObject();

                        var writeState = 0;
                        ((BatchDeleteItemBuilder) builder).GetPrimaryKeyNode().Write(in ddbWriter, classInfo, ref writeState);

                        writer.WriteEndObject();
                        writer.WriteEndObject();

                        break;
                    }
                }
            }

            writer.WriteEndArray();
        }

        private readonly struct BatchWriteNodeComparer : IComparer<(DdbClassInfo ClassInfo, IBatchWriteBuilder Builder)>
        {
            public int Compare((DdbClassInfo ClassInfo, IBatchWriteBuilder Builder) x, (DdbClassInfo ClassInfo, IBatchWriteBuilder Builder) y) =>
                string.Compare(x.Builder.TableName ?? x.ClassInfo.TableName, y.Builder.TableName ?? y.ClassInfo.TableName, StringComparison.Ordinal);
        }
    }
}
