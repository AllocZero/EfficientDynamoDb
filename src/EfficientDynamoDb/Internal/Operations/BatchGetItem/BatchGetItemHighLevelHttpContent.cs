using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading.Tasks;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.FluentCondition.Factories;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Internal.Metadata;
using EfficientDynamoDb.Internal.Operations.Shared;
using EfficientDynamoDb.Operations.BatchGetItem;
using EfficientDynamoDb.Operations.Query;

namespace EfficientDynamoDb.Internal.Operations.BatchGetItem
{
    internal sealed class BatchGetItemHighLevelHttpContent : BatchItemHttpContent
    {
        private const int OperationsLimit = 100;

        private readonly BuilderNode _node;
        private readonly DynamoDbContext _context;

        public BatchGetItemHighLevelHttpContent(DynamoDbContext context, BuilderNode node) : base("DynamoDB_20120810.BatchGetItem")
        {
            _node = node;
            _context = context;
        }

        protected override async ValueTask WriteDataAsync(DdbWriter ddbWriter)
        {
            var writer = ddbWriter.JsonWriter;
            writer.WriteStartObject();

            var currentNode = _node;
            var writeState = 0;

            while (currentNode != null)
            {
                if (currentNode.Type == BuilderNodeType.BatchItems)
                {
                    writer.WritePropertyName(DdbEncodedNames.RequestItems);
                    writer.WriteStartObject();

                    if (currentNode is BatchItemsNode<IBatchGetItemBuilder> rawItemsNode)
                    {
                        await WriteItemsAsync(ddbWriter, rawItemsNode).ConfigureAwait(false);
                    }
                    else
                    {
                        var tablesNode = (BatchItemsNode<IBatchGetTableBuilder>) currentNode;

                        await WriteTablesAsync(ddbWriter, tablesNode).ConfigureAwait(false);
                    }

                    writer.WriteEndObject();
                }
                else
                {
                    currentNode.WriteValue(in ddbWriter, ref writeState);
                }

                currentNode = currentNode.Next;
            }

            writer.WriteEndObject();
        }

        private async ValueTask WriteItemsAsync(DdbWriter ddbWriter, BatchItemsNode<IBatchGetItemBuilder> itemsNode)
        {
            var writer = ddbWriter.JsonWriter;
            var operationsCount = 0;
            var sortedBuilders = ArrayPool<(DdbClassInfo ClassInfo, IBatchGetItemBuilder Builder)>.Shared.Rent(OperationsLimit);

            try
            {
                string? firstTable = null;
                var needsSort = false;

                foreach (var item in itemsNode.Value)
                {
                    if (operationsCount == OperationsLimit)
                        throw new DdbException($"Batch get item request can't contain more than {OperationsLimit} operations.");

                    var classInfo = _context.Config.Metadata.GetOrAddClassInfo(item.GetEntityType());
                    var tableName = item.TableName ?? classInfo.TableName;
                    if (operationsCount == 0)
                        firstTable = tableName;
                    else if (!needsSort && !string.Equals(firstTable, tableName, StringComparison.Ordinal))
                        needsSort = true;

                    sortedBuilders[operationsCount++] = (classInfo, item);
                }

                if (operationsCount == 0)
                    return;

                if (needsSort)
                    sortedBuilders.AsSpan(0, operationsCount).Sort(default(BatchGetNodeComparer));

                string? currentTable = null;
                for (var i = 0; i < operationsCount; i++)
                {
                    var (classInfo, builder) = sortedBuilders[i];
                    var tableName = builder.TableName ?? classInfo.TableName;

                    if (currentTable != tableName)
                    {
                        if (i != 0)
                        {
                            writer.WriteEndArray();
                            writer.WriteEndObject();
                        }

                        WriteTableNameAsKey(writer, _context.Config.TableNamePrefix, tableName!);
                        writer.WriteStartObject();

                        writer.WritePropertyName(DdbEncodedNames.Keys);
                        writer.WriteStartArray();

                        currentTable = tableName;
                    }

                    builder.GetPrimaryKeyNode().WriteValueWithoutKey(in ddbWriter, classInfo);

                    if (ddbWriter.ShouldFlush)
                        await ddbWriter.FlushAsync().ConfigureAwait(false);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            finally
            {
                sortedBuilders.AsSpan(0, operationsCount).Clear();
                ArrayPool<(DdbClassInfo ClassInfo, IBatchGetItemBuilder Builder)>.Shared.Return(sortedBuilders);
            }
        }

        private async ValueTask WriteTablesAsync(DdbWriter ddbWriter, BatchItemsNode<IBatchGetTableBuilder> tablesNode)
        {
            var writer = ddbWriter.JsonWriter;
            DdbExpressionVisitor? visitor = null;

            try
            {
                foreach (var tableBuilder in tablesNode.Value)
                {
                    WriteTableNameAsKey(writer, _context.Config.TableNamePrefix, GetTableName(tableBuilder));
                    writer.WriteStartObject();

                    var hasProjections = false;
                    var itemsWritten = false;
                    var writeState = 0;

                    foreach (var tableNode in tableBuilder.GetNode())
                    {
                        switch (tableNode.Type)
                        {
                            case BuilderNodeType.Primitive:
                                tableNode.WriteValue(in ddbWriter, ref writeState);
                                break;
                            case BuilderNodeType.ProjectedAttributes:
                                hasProjections = true;
                                break;
                            case BuilderNodeType.BatchItems:
                                if (itemsWritten)
                                    break;

                                writer.WritePropertyName(DdbEncodedNames.Keys);
                                writer.WriteStartArray();

                                var itemsNode = (BatchItemsNode<IBatchGetItemBuilder>) tableNode;

                                foreach (var itemBuilder in itemsNode.Value)
                                {
                                    itemBuilder.GetPrimaryKeyNode().WriteValueWithoutKey(in ddbWriter, _context.Config.Metadata.GetOrAddClassInfo(itemBuilder.GetEntityType()));

                                    if (ddbWriter.ShouldFlush)
                                        await ddbWriter.FlushAsync().ConfigureAwait(false);
                                }

                                writer.WriteEndArray();

                                itemsWritten = true;
                                break;
                        }
                    }

                    if (hasProjections)
                    {
                        visitor ??= DdbExpressionVisitor.Rent(_context.Config.Metadata);
                        writer.WriteProjectionExpression(ref visitor, tableBuilder.GetNode(), _context.Config.Metadata);
                    }

                    writer.WriteEndObject();
                }
            }
            finally
            {
                if (visitor != null)
                    DdbExpressionVisitor.Return(visitor);
            }
        }

        private string GetTableName(IBatchGetTableBuilder tableBuilder)
        {
            foreach (var node in tableBuilder.GetNode())
            {
                if (node.Type == BuilderNodeType.TableName)
                    return ((TableNameNode) node).Value;
            }

            return _context.Config.Metadata.GetOrAddClassInfo(tableBuilder.GetTableType()).TableName!;
        }

        private readonly struct BatchGetNodeComparer : IComparer<(DdbClassInfo ClassInfo, IBatchGetItemBuilder Builder)>
        {
            public int Compare((DdbClassInfo ClassInfo, IBatchGetItemBuilder Builder) x, (DdbClassInfo ClassInfo, IBatchGetItemBuilder Builder) y) =>
                string.Compare(x.Builder.TableName ?? x.ClassInfo.TableName, y.Builder.TableName ?? y.ClassInfo.TableName, StringComparison.Ordinal);
        }
    }
}
