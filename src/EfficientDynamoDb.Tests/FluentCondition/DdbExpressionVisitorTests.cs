using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.FluentCondition.Factories;
using EfficientDynamoDb.Internal.Core;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.FluentCondition;

[TestFixture]
public class DdbExpressionVisitorTests
{
    private class NestedItem
    {
        [DynamoDbProperty("p1")]
        public string P1 { get; set; } = string.Empty;
    }

    private class SampleEntity
    {
        [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
        public string Pk { get; set; } = string.Empty;

        [DynamoDbProperty("num")]
        public int Num { get; set; }

        [DynamoDbProperty("nested")]
        public NestedItem Nested { get; set; } = new();

        [DynamoDbProperty("items")]
        public List<NestedItem> Items { get; set; } = new();

        [DynamoDbProperty("arr")]
        public NestedItem[] Arr { get; set; } = Array.Empty<NestedItem>();

        [DynamoDbProperty("map")]
        public Dictionary<string, NestedItem> Map { get; set; } = new();
    }

    [Test]
    public void Visit_HandlesSimpleNestedIndexedConvertedAndPooledExpressions()
    {
        var metadata = new DynamoDbContextMetadata(Array.Empty<DdbConverter>());
        var visitor = DdbExpressionVisitor.Rent(metadata);
        try
        {
            Expression<Func<SampleEntity, string>> simple = x => x.Pk;
            visitor.Visit<SampleEntity>(simple);
            visitor.Builder.ToString().ShouldBe("#f0");

            Expression<Func<SampleEntity, object>> boxed = x => x.Num;
            visitor.Visit<SampleEntity>(boxed);
            visitor.Builder.ToString().ShouldBe("#f1");

            Expression<Func<SampleEntity, string>> nested = x => x.Nested.P1;
            visitor.Visit<SampleEntity>(nested);
            visitor.Builder.ToString().ShouldBe("#f2.#f3");

            Expression<Func<SampleEntity, string>> listIndexed = x => x.Items[2].P1;
            visitor.Visit<SampleEntity>(listIndexed);
            visitor.Builder.ToString().ShouldBe("#f4[2].#f5");

            var arrIdx = 1;
            Expression<Func<SampleEntity, string>> arrayIndexed = x => x.Arr[arrIdx].P1;
            visitor.Visit<SampleEntity>(arrayIndexed);
            visitor.Builder.ToString().ShouldBe("#f6[1].#f7");

            Expression<Func<SampleEntity, string>> dictIndexed = x => x.Map["key"].P1;
            visitor.Visit<SampleEntity>(dictIndexed);
            visitor.Builder.ToString().ShouldBe("#f8.key.#f9");

            visitor.CachedAttributeNames.ShouldBe(["pk", "num", "nested", "p1", "items", "p1", "arr", "p1", "map", "p1"]);
        }
        finally
        {
            DdbExpressionVisitor.Return(visitor);
        }

        // Verify rented visitor is cleanly reset
        var reused = DdbExpressionVisitor.Rent(metadata);
        try
        {
            reused.CachedAttributeNames.Count.ShouldBe(0);
            reused.Builder.Length.ShouldBe(0);
        }
        finally
        {
            DdbExpressionVisitor.Return(reused);
        }
    }

    [Test]
    public void NoAllocStringBuilder_AppendInt_FormatsSingleAndResizedValues()
    {
        var builder = new NoAllocStringBuilder(stackalloc char[4], true);
        try
        {
            builder.Append("#f");
            builder.Append(42);
            builder.Append(":");
            builder.Append(123456);
            builder.GetBuffer().ToString().ShouldBe("#f42:123456");
        }
        finally
        {
            builder.Dispose();
        }
    }
}
