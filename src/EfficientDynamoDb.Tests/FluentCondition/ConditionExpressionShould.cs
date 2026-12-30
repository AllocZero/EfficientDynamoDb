using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.FluentCondition.Core;
using EfficientDynamoDb.FluentCondition.Core.AttributeFilters;
using NUnit.Framework;

namespace EfficientDynamoDb.Tests.FluentCondition
{
    [TestFixture]
    public class ConditionExpressionShould
    {
        private static readonly IAttributeFilter<Entity> A = Condition<Entity>.On(x => x.A);
        private static readonly IAttributeFilter<Entity> Name = Condition<Entity>.On(x => x.Name);
        private static readonly ISizeOfAttributeFilter<Entity> NameSize = Condition<Entity>.OnSizeOf(x => x.Name);
        private static readonly Expression<Func<Entity, int>> B = x => x.B;
        private static readonly Expression<Func<Entity, int>> C = x => x.C;

        private static IEnumerable<TestCaseData> Conditions()
        {
            yield return Case(A.EqualTo(1), "#f0 = :v0", "a", "{\"N\":\"1\"}");
            yield return Case(A.EqualTo(x => x.B), "#f0 = #f1", "a b");
            yield return Case(A.NotEqualTo(1), "#f0 <> :v0", "a", "{\"N\":\"1\"}");
            yield return Case(A.NotEqualTo(x => x.B), "#f0 <> #f1", "a b");
            yield return Case(A.LessThan(1), "#f0 < :v0", "a", "{\"N\":\"1\"}");
            yield return Case(A.LessThan(x => x.B), "#f0 < #f1", "a b");
            yield return Case(A.LessThanOrEqualTo(1), "#f0 <= :v0", "a", "{\"N\":\"1\"}");
            yield return Case(A.LessThanOrEqualTo(x => x.B), "#f0 <= #f1", "a b");
            yield return Case(A.GreaterThan(1), "#f0 > :v0", "a", "{\"N\":\"1\"}");
            yield return Case(A.GreaterThan(x => x.B), "#f0 > #f1", "a b");
            yield return Case(A.GreaterThanOrEqualTo(1), "#f0 >= :v0", "a", "{\"N\":\"1\"}");
            yield return Case(A.GreaterThanOrEqualTo(x => x.B), "#f0 >= #f1", "a b");

            yield return Case(A.Between(1, 2), "#f0 BETWEEN :v0 AND :v1", "a", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(A.Between(x => x.B, 2), "#f0 BETWEEN #f1 AND :v0", "a b", "{\"N\":\"2\"}");
            yield return Case(A.Between(1, x => x.C), "#f0 BETWEEN :v0 AND #f1", "a c", "{\"N\":\"1\"}");
            yield return Case(A.Between(x => x.B, x => x.C), "#f0 BETWEEN #f1 AND #f2", "a b c");
            yield return Case(A.In(1, 2, 3), "#f0 IN (:v0, :v1, :v2)", "a", "{\"N\":\"1\"}", "{\"N\":\"2\"}", "{\"N\":\"3\"}");
            yield return Case(A.In<int>(B, C), "#f0 IN (#f1, #f2)", "a b c");

            yield return Case(Name.BeginsWith("n"), "begins_with(#f0,:v0)", "name", "{\"S\":\"n\"}");
            yield return Case(Name.BeginsWith(x => x.Other), "begins_with(#f0,#f1)", "name other");
            yield return Case(Name.Contains("n"), "contains (#f0,:v0)", "name", "{\"S\":\"n\"}");
            yield return Case(A.Exists(), "attribute_exists(#f0)", "a");
            yield return Case(A.NotExists(), "attribute_not_exists(#f0)", "a");

            yield return Case(NameSize.EqualTo(1), "size(#f0) = :v0", "name", "{\"N\":\"1\"}");
            yield return Case(NameSize.EqualToSizeOf(x => x.Other), "size(#f0) = size(#f1)", "name other");
            yield return Case(NameSize.Between(1, 2), "size(#f0) BETWEEN :v0 AND :v1", "name", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(A.EqualToSizeOf(x => x.Name), "#f0 = size(#f1)", "a name");

            yield return Case(Joiner.And(A.EqualTo(1), Name.EqualTo("n")), "(#f0 = :v0)AND(#f1 = :v1)", "a name", "{\"N\":\"1\"}", "{\"S\":\"n\"}");
            yield return Case(Joiner.Or(A.EqualTo(1), Name.EqualTo("n")), "(#f0 = :v0)OR(#f1 = :v1)", "a name", "{\"N\":\"1\"}", "{\"S\":\"n\"}");
            yield return Case(Joiner.Not(A.EqualTo(1)), "NOT(#f0 = :v0)", "a", "{\"N\":\"1\"}");
            yield return Case(A.EqualTo(1) & (Name.EqualTo("n") | !A.Exists()), "(#f0 = :v0)AND((#f1 = :v1)OR(NOT(attribute_exists(#f2))))", "a name a",
                "{\"N\":\"1\"}", "{\"S\":\"n\"}");
        }

        [TestCaseSource(nameof(Conditions))]
        public async Task WriteOperator(FilterBase condition, string expression, string names, string[] values)
        {
            using var request = new RequestCapture();

            await request.Context.Scan<Entity>().WithFilterExpression(condition).ToPageAsync();

            request.ShouldHaveExpression("FilterExpression", expression);
            request.ShouldHaveNames(names);
            request.ShouldHaveValues(values);
        }

        [Test]
        public async Task ContinueNumberingAcrossQueryExpressions()
        {
            using var request = new RequestCapture();
            var key = "a.b";

            await request.Context.Query<Entity>()
                .WithKeyExpression(x => x.On(y => y.Pk).EqualTo("pk"))
                .WithFilterExpression(x => x.On(y => y.Map[key]).EqualTo(1))
                .WithProjectedAttributes(x => x.Name, x => x.Map[key])
                .ToPageAsync();

            request.ShouldHaveExpression("KeyConditionExpression", "#f0 = :v0");
            request.ShouldHaveExpression("FilterExpression", "#f1.#f2 = :v1");
            request.ShouldHaveExpression("ProjectionExpression", "#f3,#f4.#f5");
            request.ShouldHaveNames("pk map a.b name map a.b");
            request.ShouldHaveValues("{\"S\":\"pk\"}", "{\"N\":\"1\"}");
        }

        private static TestCaseData Case(FilterBase condition, string expression, string names, params string[] values) =>
            new TestCaseData(condition, expression, names, values).SetArgDisplayNames(expression, names);

        [DynamoDbTable("entities")]
        private sealed class Entity
        {
            [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
            public string Pk { get; set; } = "";

            [DynamoDbProperty("a")]
            public int A { get; set; }

            [DynamoDbProperty("b")]
            public int B { get; set; }

            [DynamoDbProperty("c")]
            public int C { get; set; }

            [DynamoDbProperty("name")]
            public string Name { get; set; } = "";

            [DynamoDbProperty("other")]
            public string Other { get; set; } = "";

            [DynamoDbProperty("map")]
            public Dictionary<string, int> Map { get; set; } = new Dictionary<string, int>();
        }
    }
}
