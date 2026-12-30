using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.Converters.Collections;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.FluentCondition.Core;
using EfficientDynamoDb.FluentCondition.Core.AttributeFilters;
using EfficientDynamoDb.Internal.Converters.Collections;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.FluentCondition
{
    [TestFixture]
    public class ConditionExpressionShould
    {
        private static readonly IAttributeFilter<Entity> A = Condition<Entity>.On(x => x.A);
        private static readonly IAttributeFilter<Entity> Name = Condition<Entity>.On(x => x.Name);
        private static readonly IAttributeFilter<Entity> Numbers = Condition<Entity>.On(x => x.Numbers);
        private static readonly ISizeOfAttributeFilter<Entity> NameSize = Condition<Entity>.OnSizeOf(x => x.Name);
        private static readonly Expression<Func<Entity, int>> B = x => x.B;
        private static readonly Expression<Func<Entity, int>> C = x => x.C;
        private static readonly Expression<Func<Entity, string>> Other = x => x.Other;
        private static readonly Expression<Func<Entity, string>> Pk = x => x.Pk;

        private static IEnumerable<TestCaseData> Conditions()
        {
            yield return Case(() => A.EqualTo(1), "#f0 = :v0", "a", "{\"N\":\"1\"}");
            yield return Case(() => A.EqualTo(x => x.B), "#f0 = #f1", "a b");
            yield return Case(() => A.NotEqualTo(1), "#f0 <> :v0", "a", "{\"N\":\"1\"}");
            yield return Case(() => A.NotEqualTo(x => x.B), "#f0 <> #f1", "a b");
            yield return Case(() => A.LessThan(1), "#f0 < :v0", "a", "{\"N\":\"1\"}");
            yield return Case(() => A.LessThan(x => x.B), "#f0 < #f1", "a b");
            yield return Case(() => A.LessThanOrEqualTo(1), "#f0 <= :v0", "a", "{\"N\":\"1\"}");
            yield return Case(() => A.LessThanOrEqualTo(x => x.B), "#f0 <= #f1", "a b");
            yield return Case(() => A.GreaterThan(1), "#f0 > :v0", "a", "{\"N\":\"1\"}");
            yield return Case(() => A.GreaterThan(x => x.B), "#f0 > #f1", "a b");
            yield return Case(() => A.GreaterThanOrEqualTo(1), "#f0 >= :v0", "a", "{\"N\":\"1\"}");
            yield return Case(() => A.GreaterThanOrEqualTo(x => x.B), "#f0 >= #f1", "a b");

            yield return Case(() => A.Between(1, 2), "#f0 BETWEEN :v0 AND :v1", "a", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(() => A.Between(x => x.B, 2), "#f0 BETWEEN #f1 AND :v0", "a b", "{\"N\":\"2\"}");
            yield return Case(() => A.Between(1, x => x.C), "#f0 BETWEEN :v0 AND #f1", "a c", "{\"N\":\"1\"}");
            yield return Case(() => A.Between(x => x.B, x => x.C), "#f0 BETWEEN #f1 AND #f2", "a b c");
            yield return Case(() => A.In(1, 2, 3), "#f0 IN (:v0, :v1, :v2)", "a", "{\"N\":\"1\"}", "{\"N\":\"2\"}", "{\"N\":\"3\"}");
            yield return Case(() => A.In<int>(B, C), "#f0 IN (#f1, #f2)", "a b c");

            yield return Case(() => Name.BeginsWith("n"), "begins_with(#f0,:v0)", "name", "{\"S\":\"n\"}");
            yield return Case(() => Name.BeginsWith(x => x.Other), "begins_with(#f0,#f1)", "name other");
            yield return Case(() => Name.Contains("n"), "contains (#f0,:v0)", "name", "{\"S\":\"n\"}");
            yield return Case(() => Name.Contains(x => x.Other), "contains (#f0,#f1)", "name other");
            yield return Case(() => Numbers.Contains(1), "contains (#f0,:v0)", "numbers", "{\"N\":\"1\"}");
            yield return Case(() => Numbers.ContainsSizeOf(x => x.Name), "contains (#f0,size(#f1))", "numbers name");
            yield return Case(() => A.Exists(), "attribute_exists(#f0)", "a");
            yield return Case(() => A.NotExists(), "attribute_not_exists(#f0)", "a");
            yield return Case(() => A.OfType(AttributeType.Number), "attribute_type(#f0,:v0)", "a", "{\"S\":\"N\"}");

            yield return Case(() => NameSize.EqualTo(1), "size(#f0) = :v0", "name", "{\"N\":\"1\"}");
            yield return Case(() => NameSize.EqualTo(x => x.B), "size(#f0) = #f1", "name b");
            yield return Case(() => NameSize.EqualToSizeOf(x => x.Other), "size(#f0) = size(#f1)", "name other");
            yield return Case(() => NameSize.NotEqualTo(1), "size(#f0) <> :v0", "name", "{\"N\":\"1\"}");
            yield return Case(() => NameSize.NotEqualTo(x => x.B), "size(#f0) <> #f1", "name b");
            yield return Case(() => NameSize.NotEqualToSizeOf(x => x.Other), "size(#f0) <> size(#f1)", "name other");
            yield return Case(() => NameSize.LessThan(1), "size(#f0) < :v0", "name", "{\"N\":\"1\"}");
            yield return Case(() => NameSize.LessThan(x => x.B), "size(#f0) < #f1", "name b");
            yield return Case(() => NameSize.LessThanSizeOf(x => x.Other), "size(#f0) < size(#f1)", "name other");
            yield return Case(() => NameSize.LessThanOrEqualTo(1), "size(#f0) <= :v0", "name", "{\"N\":\"1\"}");
            yield return Case(() => NameSize.LessThanOrEqualTo(x => x.B), "size(#f0) <= #f1", "name b");
            yield return Case(() => NameSize.LessThanOrEqualToSizeOf(x => x.Other), "size(#f0) <= size(#f1)", "name other");
            yield return Case(() => NameSize.GreaterThan(1), "size(#f0) > :v0", "name", "{\"N\":\"1\"}");
            yield return Case(() => NameSize.GreaterThan(x => x.B), "size(#f0) > #f1", "name b");
            yield return Case(() => NameSize.GreaterThanSizeOf(x => x.Other), "size(#f0) > size(#f1)", "name other");
            yield return Case(() => NameSize.GreaterThanOrEqualTo(1), "size(#f0) >= :v0", "name", "{\"N\":\"1\"}");
            yield return Case(() => NameSize.GreaterThanOrEqualTo(x => x.B), "size(#f0) >= #f1", "name b");
            yield return Case(() => NameSize.GreaterThanOrEqualToSizeOf(x => x.Other), "size(#f0) >= size(#f1)", "name other");
            yield return Case(() => NameSize.Between(1, 2), "size(#f0) BETWEEN :v0 AND :v1", "name", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(() => NameSize.Between(x => x.B, 2), "size(#f0) BETWEEN #f1 AND :v0", "name b", "{\"N\":\"2\"}");
            yield return Case(() => NameSize.Between(1, x => x.C), "size(#f0) BETWEEN :v0 AND #f1", "name c", "{\"N\":\"1\"}");
            yield return Case(() => NameSize.Between(x => x.B, x => x.C), "size(#f0) BETWEEN #f1 AND #f2", "name b c");
            yield return Case(() => NameSize.BetweenSizeOfAndValue(x => x.Other, 9), "size(#f0) BETWEEN size(#f1) AND :v0", "name other", "{\"N\":\"9\"}");
            yield return Case(() => NameSize.BetweenValueAndSizeOf(1, x => x.Other), "size(#f0) BETWEEN :v0 AND size(#f1)", "name other", "{\"N\":\"1\"}");
            yield return Case(() => NameSize.BetweenSizeOf(x => x.Other, x => x.Pk), "size(#f0) BETWEEN size(#f1) AND size(#f2)", "name other pk");
            yield return Case(() => NameSize.In(1, 2), "size(#f0) IN (:v0, :v1)", "name", "{\"N\":\"1\"}", "{\"N\":\"2\"}");
            yield return Case(() => NameSize.In<int>(B, C), "size(#f0) IN (#f1, #f2)", "name b c");
            yield return Case(() => NameSize.InSizeOf<string>(Other, Pk), "size(#f0) IN (size(#f1), size(#f2))", "name other pk");

            yield return Case(() => A.EqualToSizeOf(x => x.Name), "#f0 = size(#f1)", "a name");
            yield return Case(() => A.NotEqualToSizeOf(x => x.Name), "#f0 <> size(#f1)", "a name");
            yield return Case(() => A.LessThanSizeOf(x => x.Name), "#f0 < size(#f1)", "a name");
            yield return Case(() => A.LessThanOrEqualToSizeOf(x => x.Name), "#f0 <= size(#f1)", "a name");
            yield return Case(() => A.GreaterThanSizeOf(x => x.Name), "#f0 > size(#f1)", "a name");
            yield return Case(() => A.GreaterThanOrEqualToSizeOf(x => x.Name), "#f0 >= size(#f1)", "a name");
            yield return Case(() => A.BetweenSizeOfAndValue(x => x.Name, 9), "#f0 BETWEEN size(#f1) AND :v0", "a name", "{\"N\":\"9\"}");
            yield return Case(() => A.BetweenValueAndSizeOf(1, x => x.Name), "#f0 BETWEEN :v0 AND size(#f1)", "a name", "{\"N\":\"1\"}");
            yield return Case(() => A.BetweenSizeOf(x => x.Name, x => x.Other), "#f0 BETWEEN size(#f1) AND size(#f2)", "a name other");
            yield return Case(() => A.InSizeOf<string>(Other, Pk), "#f0 IN (size(#f1), size(#f2))", "a other pk");

            yield return Case(() => Joiner.And(A.EqualTo(1), Name.EqualTo("n")), "(#f0 = :v0)AND(#f1 = :v1)", "a name", "{\"N\":\"1\"}", "{\"S\":\"n\"}");
            yield return Case(() => Joiner.Or(A.EqualTo(1), Name.EqualTo("n")), "(#f0 = :v0)OR(#f1 = :v1)", "a name", "{\"N\":\"1\"}", "{\"S\":\"n\"}");
            yield return Case(() => Joiner.Not(A.EqualTo(1)), "NOT(#f0 = :v0)", "a", "{\"N\":\"1\"}");
            yield return Case(() => A.EqualTo(1) & (Name.EqualTo("n") | !A.Exists()), "(#f0 = :v0)AND((#f1 = :v1)OR(NOT(attribute_exists(#f2))))", "a name a",
                "{\"N\":\"1\"}", "{\"S\":\"n\"}");
        }

        [TestCaseSource(nameof(Conditions))]
        public async Task WriteOperator(Expression<Func<FilterBase>> condition, string expression, string names, string[] values)
        {
            using var request = new RequestCapture();

            await request.Context.Scan<Entity>().WithFilterExpression(condition.Compile()()).ToPageAsync();

            request.ShouldHaveExpression("FilterExpression", expression);
            request.ShouldHaveNames(names);
            request.ShouldHaveValues(values);
        }

        [TestCase(typeof(IAttributeFilter<Entity>))]
        [TestCase(typeof(ISizeOfAttributeFilter<Entity>))]
        public void HaveTestCaseForEveryOperator(Type operators) => OperatorCalls.FindMissing(operators, Conditions()).ShouldBeEmpty();

        private static IEnumerable<TestCaseData> ListConditions()
        {
            var filter = Condition.ForEntity<ListsEntity>();

            yield return ListCase("list", filter.On(x => x.List).Contains(1), "{\"N\":\"1\"}");
            yield return ListCase("array", filter.On(x => x.Array).Contains("a"), "{\"S\":\"a\"}");
            yield return ListCase("ilist", filter.On(x => x.IList).Contains(1), "{\"N\":\"1\"}");
            yield return ListCase("read_only_list", filter.On(x => x.ReadOnlyList).Contains(1), "{\"N\":\"1\"}");
            yield return ListCase("read_only_collection", filter.On(x => x.ReadOnlyCollection).Contains(1), "{\"N\":\"1\"}");
            yield return ListCase("nullables", filter.On(x => x.Nullables).Contains<int?>(1), "{\"N\":\"1\"}");
            yield return ListCase("lists", filter.On(x => x.Lists).Contains(new List<int> { 1 }), "{\"L\":[{\"N\":\"1\"}]}");
            yield return ListCase("items", filter.On(x => x.Items).Contains(new Item { Name = "a" }), "{\"M\":{\"name\":{\"S\":\"a\"}}}");
            yield return ListCase("sdk_enums", filter.On(x => x.SdkEnums).Contains(DayOfWeek.Friday), "{\"N\":\"5\"}");
            yield return ListCase("enum_names", filter.On(x => x.EnumNames).Contains(DayOfWeek.Friday), "{\"S\":\"Friday\"}");
        }

        [TestCaseSource(nameof(ListConditions))]
        public async Task WriteListElement(string name, FilterBase condition, string value)
        {
            using var request = new RequestCapture();

            await request.Context.Scan<ListsEntity>().WithFilterExpression(condition).ToPageAsync();

            request.ShouldHaveExpression("FilterExpression", "contains (#f0,:v0)");
            request.ShouldHaveNames(name);
            request.ShouldHaveValues(value);
        }

        [Test]
        public async Task ThrowWhenListElementHasDifferentType()
        {
            using var request = new RequestCapture();
            var condition = Condition<ListsEntity>.On(x => x.List).Contains("1");

            var exception = await Should.ThrowAsync<InvalidCastException>(() => request.Context.Scan<ListsEntity>().WithFilterExpression(condition).ToPageAsync());

            exception.Message.ShouldStartWith("Cannot cast type \"String\" provided in condition to property type \"Int32\".");
        }

        [TestCase(AttributeType.String, "S")]
        [TestCase(AttributeType.Number, "N")]
        [TestCase(AttributeType.Bool, "BOOL")]
        [TestCase(AttributeType.Map, "M")]
        [TestCase(AttributeType.List, "L")]
        [TestCase(AttributeType.StringSet, "SS")]
        [TestCase(AttributeType.NumberSet, "NS")]
        [TestCase(AttributeType.Null, "NULL")]
        [TestCase(AttributeType.Binary, "B")]
        [TestCase(AttributeType.BinarySet, "BS")]
        public async Task WriteAttributeType(AttributeType type, string typeName)
        {
            using var request = new RequestCapture();

            await request.Context.Scan<Entity>().WithFilterExpression(A.OfType(type)).ToPageAsync();

            request.ShouldHaveExpression("FilterExpression", "attribute_type(#f0,:v0)");
            request.ShouldHaveNames("a");
            request.ShouldHaveValues($"{{\"S\":\"{typeName}\"}}");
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

        private static TestCaseData Case(Expression<Func<FilterBase>> condition, string expression, string names, params string[] values) =>
            new TestCaseData(condition, expression, names, values).SetArgDisplayNames(expression, names);

        private static TestCaseData ListCase(string name, FilterBase condition, string value) =>
            new TestCaseData(name, condition, value).SetArgDisplayNames(name);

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

            [DynamoDbProperty("numbers")]
            public HashSet<int> Numbers { get; set; } = new HashSet<int>();

            [DynamoDbProperty("map")]
            public Dictionary<string, int> Map { get; set; } = new Dictionary<string, int>();
        }

        [DynamoDbTable("lists")]
        private sealed class ListsEntity
        {
            [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
            public string Pk { get; set; } = "";

            [DynamoDbProperty("list")]
            public List<int> List { get; set; } = new List<int>();

            [DynamoDbProperty("array")]
            public string[] Array { get; set; } = new string[0];

            [DynamoDbProperty("ilist")]
            public IList<int> IList { get; set; } = new List<int>();

            [DynamoDbProperty("read_only_list")]
            public IReadOnlyList<int> ReadOnlyList { get; set; } = new List<int>();

            [DynamoDbProperty("read_only_collection")]
            public IReadOnlyCollection<int> ReadOnlyCollection { get; set; } = new List<int>();

            [DynamoDbProperty("nullables")]
            public List<int?> Nullables { get; set; } = new List<int?>();

            [DynamoDbProperty("lists")]
            public List<List<int>> Lists { get; set; } = new List<List<int>>();

            [DynamoDbProperty("items")]
            public List<Item> Items { get; set; } = new List<Item>();

            [DynamoDbProperty("sdk_enums", typeof(SdkEnumHashSetConverter<DayOfWeek>))]
            public HashSet<DayOfWeek> SdkEnums { get; set; } = new HashSet<DayOfWeek>();

            [DynamoDbProperty("enum_names", typeof(EnumNamesConverter))]
            public List<DayOfWeek> EnumNames { get; set; } = new List<DayOfWeek>();
        }

        private sealed class Item
        {
            [DynamoDbProperty("name")]
            public string Name { get; set; } = "";
        }

        private sealed class EnumNamesConverter : CollectionDdbConverter<List<DayOfWeek>, List<DayOfWeek>, DayOfWeek>
        {
            public EnumNamesConverter() : base(new StringEnumDdbConverter<DayOfWeek>())
            {
            }

            protected override void Add(List<DayOfWeek> collection, DayOfWeek item, int index) => collection.Add(item);

            protected override List<DayOfWeek> ToResult(List<DayOfWeek> collection) => collection;

            public override List<DayOfWeek> Read(in AttributeValue attributeValue) => throw new NotSupportedException();

            public override AttributeValue Write(ref List<DayOfWeek> value) => throw new NotSupportedException();
        }
    }
}
