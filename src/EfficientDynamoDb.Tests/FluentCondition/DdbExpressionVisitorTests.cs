using System;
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
    private class SampleEntity
    {
        [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
        public string Pk { get; set; } = string.Empty;
    }

    [Test]
    public void Rent_ReusesResetVisitorAndHandlesNestedRent()
    {
        var metadata1 = new DynamoDbContextMetadata(Array.Empty<DdbConverter>());
        var metadata2 = new DynamoDbContextMetadata(Array.Empty<DdbConverter>());

        var first = DdbExpressionVisitor.Rent(metadata1);
        DdbExpressionVisitor? nested = null;
        try
        {
            Expression<Func<SampleEntity, string>> expr = x => x.Pk;
            first.Visit<SampleEntity>(expr);
            first.Builder.ToString().ShouldBe("#f0");
            first.CachedAttributeNames.ShouldBe(["pk"]);

            // Nested rent must return a distinct instance so outer state isn't clobbered
            nested = DdbExpressionVisitor.Rent(metadata2);
            nested.ShouldNotBeSameAs(first);
            nested.Metadata.ShouldBeSameAs(metadata2);
            nested.CachedAttributeNames.Count.ShouldBe(0);
            nested.Builder.Length.ShouldBe(0);
        }
        finally
        {
            if (nested != null)
                DdbExpressionVisitor.Return(nested);
            DdbExpressionVisitor.Return(first);
        }

        // Subsequent rent gets the cached instance cleanly reset with updated metadata
        var reused = DdbExpressionVisitor.Rent(metadata2);
        try
        {
            reused.ShouldBeSameAs(first);
            reused.Metadata.ShouldBeSameAs(metadata2);
            reused.CachedAttributeNames.Count.ShouldBe(0);
            reused.Builder.Length.ShouldBe(0);
            reused.ClassInfo.ShouldBeNull();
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
