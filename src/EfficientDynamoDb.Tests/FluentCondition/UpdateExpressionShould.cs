using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.FluentCondition;
using EfficientDynamoDb.Operations.UpdateItem;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.FluentCondition
{
    [TestFixture]
    public class UpdateExpressionShould
    {
        private static readonly List<string> List1 = new List<string> {"1"};
        private static readonly List<string> List2 = new List<string> {"2"};

        private static IEnumerable<TestCaseData> Updates()
        {
            yield return Case(x => x.On(y => y.A).Assign(1), "SET #f0 = :v0", "a", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).Assign(y => y.B), "SET #f0 = #f1", "a b");
            yield return Case(x => x.On(y => y.A).Assign(y => y.B, 1), "SET #f0 = if_not_exists(#f1,:v0)", "a b", "{\"N\":\"1\"}");

            yield return Case(x => x.On(y => y.A).AssignSum(y => y.B, y => y.C), "SET #f0 = #f1 + #f2", "a b c");
            yield return Case(x => x.On(y => y.A).AssignSum(y => y.B, 1, y => y.C), "SET #f0 = if_not_exists(#f1,:v0) + #f2", "a b c", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).AssignSum(y => y.B, y => y.C, 1), "SET #f0 = #f1 + if_not_exists(#f2,:v0)", "a b c", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).AssignSum(y => y.B, 1, y => y.C, 2), "SET #f0 = if_not_exists(#f1,:v0) + if_not_exists(#f2,:v1)", "a b c",
                "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).AssignSum(y => y.B, 1), "SET #f0 = #f1 + :v0", "a b", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).AssignSum(y => y.B, 1, 2), "SET #f0 = if_not_exists(#f1,:v0) + :v1", "a b", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).AssignSum(1, y => y.B), "SET #f0 = :v0 + #f1", "a b", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).AssignSum(1, y => y.B, 2), "SET #f0 = :v0 + if_not_exists(#f1,:v1)", "a b", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).AssignSubtraction(y => y.B, y => y.C), "SET #f0 = #f1 - #f2", "a b c");
            yield return Case(x => x.On(y => y.A).AssignSubtraction(y => y.B, 1), "SET #f0 = #f1 - :v0", "a b", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).AssignSubtraction(1, y => y.B), "SET #f0 = :v0 - #f1", "a b", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).AssignSubtraction(y => y.B, 1, y => y.C), "SET #f0 = if_not_exists(#f1,:v0) - #f2", "a b c", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).AssignSubtraction(y => y.B, y => y.C, 1), "SET #f0 = #f1 - if_not_exists(#f2,:v0)", "a b c", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).AssignSubtraction(y => y.B, 1, y => y.C, 2), "SET #f0 = if_not_exists(#f1,:v0) - if_not_exists(#f2,:v1)", "a b c", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).AssignSubtraction(y => y.B, 1, 2), "SET #f0 = if_not_exists(#f1,:v0) - :v1", "a b", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).AssignSubtraction(1, y => y.B, 2), "SET #f0 = :v0 - if_not_exists(#f1,:v1)", "a b", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).Increment(1), "SET #f0 = #f1 + :v0", "a a", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).Increment(1, 2), "SET #f0 = if_not_exists(#f1,:v0) + :v1", "a a", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).Increment(y => y.B), "SET #f0 = #f1 + #f2", "a a b");
            yield return Case(x => x.On(y => y.A).Increment(1, y => y.B), "SET #f0 = if_not_exists(#f1,:v0) + #f2", "a a b", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).Increment(1, y => y.B, 2), "SET #f0 = if_not_exists(#f1,:v0) + if_not_exists(#f2,:v1)", "a a b", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).Decrement(1), "SET #f0 = #f1 - :v0", "a a", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).Decrement(1, 2), "SET #f0 = if_not_exists(#f1,:v0) - :v1", "a a", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(x => x.On(y => y.A).Decrement(y => y.B), "SET #f0 = #f1 - #f2", "a a b");
            yield return Case(x => x.On(y => y.A).Decrement(1, y => y.B), "SET #f0 = if_not_exists(#f1,:v0) - #f2", "a a b", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.A).Decrement(1, y => y.B, 2), "SET #f0 = if_not_exists(#f1,:v0) - if_not_exists(#f2,:v1)", "a a b", "{\"N\":\"1\"}", "{\"N\":\"2\"}");

            yield return Case(x => x.On(y => y.List).AssignConcat(y => y.List2, y => y.List3), "SET #f0 = list_append(#f1,#f2)", "list list2 list3");
            yield return Case(x => x.On(y => y.List).AssignConcat(y => y.List2, List1, y => y.List3), "SET #f0 = list_append(if_not_exists(#f1,:v0),#f2)", "list list2 list3", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).AssignConcat(y => y.List2, y => y.List3, List1), "SET #f0 = list_append(#f1,if_not_exists(#f2,:v0))", "list list2 list3", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).AssignConcat(y => y.List2, List1, y => y.List3, List2), "SET #f0 = list_append(if_not_exists(#f1,:v0),if_not_exists(#f2,:v1))", "list list2 list3", "{\"L\":[{\"S\":\"1\"}]}", "{\"L\":[{\"S\":\"2\"}]}");
            yield return Case(x => x.On(y => y.List).AssignConcat(y => y.List2, List1), "SET #f0 = list_append(#f1,:v0)", "list list2", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).AssignConcat(y => y.List2, List1, List2), "SET #f0 = list_append(if_not_exists(#f1,:v0),:v1)", "list list2", "{\"L\":[{\"S\":\"1\"}]}", "{\"L\":[{\"S\":\"2\"}]}");
            yield return Case(x => x.On(y => y.List).AssignConcat(List1, y => y.List2), "SET #f0 = list_append(:v0,#f1)", "list list2", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).AssignConcat(List1, y => y.List2, List2), "SET #f0 = list_append(:v0,if_not_exists(#f1,:v1))", "list list2", "{\"L\":[{\"S\":\"1\"}]}", "{\"L\":[{\"S\":\"2\"}]}");
            yield return Case(x => x.On(y => y.List).Append(List1), "SET #f0 = list_append(#f1,:v0)", "list list", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).Append(List1, List2), "SET #f0 = list_append(if_not_exists(#f1,:v0),:v1)", "list list",
                "{\"L\":[{\"S\":\"1\"}]}", "{\"L\":[{\"S\":\"2\"}]}");
            yield return Case(x => x.On(y => y.List).Append(y => y.List2), "SET #f0 = list_append(#f1,#f2)", "list list list2");
            yield return Case(x => x.On(y => y.List).Append(y => y.List2, List1), "SET #f0 = list_append(#f1,if_not_exists(#f2,:v0))", "list list list2",
                "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).Append(List1, y => y.List2), "SET #f0 = list_append(if_not_exists(#f1,:v0),#f2)", "list list list2",
                "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).Append(List1, y => y.List2, List2), "SET #f0 = list_append(if_not_exists(#f1,:v0),if_not_exists(#f2,:v1))",
                "list list list2", "{\"L\":[{\"S\":\"1\"}]}", "{\"L\":[{\"S\":\"2\"}]}");
            yield return Case(x => x.On(y => y.List).Prepend(List1), "SET #f0 = list_append(:v0,#f1)", "list list", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).Prepend(List1, List2), "SET #f0 = list_append(:v0,if_not_exists(#f1,:v1))", "list list",
                "{\"L\":[{\"S\":\"2\"}]}", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).Prepend(y => y.List2), "SET #f0 = list_append(#f1,#f2)", "list list2 list");
            yield return Case(x => x.On(y => y.List).Prepend(List1, y => y.List2), "SET #f0 = list_append(#f1,if_not_exists(#f2,:v0))", "list list2 list", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).Prepend(y => y.List2, List1), "SET #f0 = list_append(if_not_exists(#f1,:v0),#f2)", "list list2 list", "{\"L\":[{\"S\":\"1\"}]}");
            yield return Case(x => x.On(y => y.List).Prepend(List1, y => y.List2, List2), "SET #f0 = list_append(if_not_exists(#f1,:v0),if_not_exists(#f2,:v1))", "list list2 list", "{\"L\":[{\"S\":\"2\"}]}", "{\"L\":[{\"S\":\"1\"}]}");

            yield return Case(x => x.On(y => y.A).Insert(1), "ADD #f0 :v0", "a", "{\"N\":\"1\"}");
            yield return Case(x => x.On(y => y.Set).Insert(new HashSet<string> {"1"}), "ADD #f0 :v0", "set", "{\"SS\":[\"1\"]}");
            yield return Case(x => x.On(y => y.Set).Remove(new HashSet<string> {"1"}), "DELETE #f0 :v0", "set", "{\"SS\":[\"1\"]}");
            yield return Case(x => x.On(y => y.A).Remove(), "REMOVE #f0", "a");
            yield return Case(x => x.On(y => y.List[2]).Remove(), "REMOVE #f0[2]", "list");
            yield return Case(x => x.On(y => y.Map["a.b"]).Remove(), "REMOVE #f0.#f1", "map a.b");

            yield return Case(x => x.On(y => y.List).Remove().On(y => y.Set).Remove(new HashSet<string> {"1"}).On(y => y.A).Assign(2).On(y => y.B).Insert(3),
                "ADD #f0 :v0 SET #f1 = :v1 REMOVE #f2 DELETE #f3 :v2", "b a list set", "{\"N\":\"3\"}", "{\"N\":\"2\"}", "{\"SS\":[\"1\"]}");
        }

        [TestCaseSource(nameof(Updates))]
        public async Task WriteOperator(Expression<Func<IUpdateEntityRequestBuilder<Entity>, IUpdateEntityRequestBuilder<Entity>>> update, string expression, string names, string[] values)
        {
            using var request = new RequestCapture();

            await update.Compile()(request.Context.UpdateItem<Entity>().WithPrimaryKey("pk")).ExecuteAsync();

            request.ShouldHaveExpression("UpdateExpression", expression);
            request.ShouldHaveNames(names);
            request.ShouldHaveValues(values);
        }

        [Test]
        public void HaveTestCaseForEveryOperator() =>
            OperatorCalls.FindMissing(typeof(IAttributeUpdate<IUpdateEntityRequestBuilder<Entity>, Entity, int>), Updates()).ShouldBeEmpty();

        [Test]
        public async Task ContinueNumberingAfterCondition()
        {
            using var request = new RequestCapture();
            var key = "a.b";

            await request.Context.UpdateItem<Entity>()
                .WithPrimaryKey("pk")
                .WithCondition(Condition<Entity>.On(x => x.Map[key]).EqualTo(1))
                .On(x => x.Map[key]).Assign(2)
                .ExecuteAsync();

            request.ShouldHaveExpression("ConditionExpression", "#f0.#f1 = :v0");
            request.ShouldHaveExpression("UpdateExpression", "SET #f2.#f3 = :v1");
            request.ShouldHaveNames("map a.b map a.b");
            request.ShouldHaveValues("{\"N\":\"1\"}", "{\"N\":\"2\"}");
        }

        private static TestCaseData Case(Expression<Func<IUpdateEntityRequestBuilder<Entity>, IUpdateEntityRequestBuilder<Entity>>> update, string expression, string names,
            params string[] values) => new TestCaseData(update, expression, names, values).SetArgDisplayNames(expression, names);

        [DynamoDbTable("entities")]
        public sealed class Entity
        {
            [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
            public string Pk { get; set; } = "";

            [DynamoDbProperty("a")]
            public int A { get; set; }

            [DynamoDbProperty("b")]
            public int B { get; set; }

            [DynamoDbProperty("c")]
            public int C { get; set; }

            [DynamoDbProperty("list")]
            public List<string> List { get; set; } = new List<string>();

            [DynamoDbProperty("list2")]
            public List<string> List2 { get; set; } = new List<string>();

            [DynamoDbProperty("list3")]
            public List<string> List3 { get; set; } = new List<string>();

            [DynamoDbProperty("set")]
            public HashSet<string> Set { get; set; } = new HashSet<string>();

            [DynamoDbProperty("map")]
            public Dictionary<string, int> Map { get; set; } = new Dictionary<string, int>();
        }
    }
}
