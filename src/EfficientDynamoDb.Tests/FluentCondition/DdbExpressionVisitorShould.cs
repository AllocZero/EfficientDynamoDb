using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.FluentCondition.Factories;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.FluentCondition
{
    [TestFixture]
    public class DdbExpressionVisitorShould
    {
        private static readonly string StaticKey = "static-key";

        [Test]
        public void UsePlaceholderForProperty()
        {
            ShouldVisit(x => x.Name, "#f0", "name");
            ShouldVisit(x => x.Item.Name, "#f0.#f1", "item", "name");
        }

        [Test]
        public void IgnoreCasts()
        {
            ShouldVisit(x => x.Count, "#f0", "count");
            ShouldVisit(x => (long) x.Count, "#f0", "count");
            ShouldVisit(x => ((Item) x.BaseItem).Name, "#f0.#f1", "base_item", "name");
            ShouldVisit(x => (x.BaseItem as Item)!.Name, "#f0.#f1", "base_item", "name");
        }

        [Test]
        public void ContinueNumberingInNextExpression()
        {
            var visitor = CreateVisitor();

            visitor.Visit<Entity>((Expression<Func<Entity, object?>>) (x => x.Item.Name));
            visitor.Visit<Entity>((Expression<Func<Entity, object?>>) (x => x.Map["key"].Name));

            visitor.Builder.ToString().ShouldBe("#f2.#f3.#f4");
            visitor.CachedAttributeNames.ShouldBe(new[] {"item", "name", "map", "key", "name"});
        }

        [Test]
        public void ThrowWhenPropertyIsNotMapped() =>
            Should.Throw<DdbException>(() => Visit(x => x.NotMapped)).Message.ShouldContain("NotMapped");

        [TestCase("theme")]
        [TestCase("user-1")]
        [TestCase("a.b")]
        [TestCase("with space")]
        [TestCase("a = b, c")]
        public void UsePlaceholderForDictionaryKey(string key) =>
            ShouldVisit(x => x.Map[key].Name, "#f0.#f1.#f2", "map", key, "name");

        [Test]
        public void UsePlaceholderForLiteralDictionaryKey() =>
            ShouldVisit(x => x.Map["user-1"], "#f0.#f1", "map", "user-1");

        [Test]
        public void UsePlaceholderForStaticFieldDictionaryKey() =>
            ShouldVisit(x => x.Map[StaticKey], "#f0.#f1", "map", "static-key");

        [Test]
        public void UsePlaceholderForInterfaceDictionaryKey()
        {
            var key = "user-1";

            ShouldVisit(x => x.InterfaceMap[key], "#f0.#f1", "interface_map", "user-1");
            ShouldVisit(x => x.ReadOnlyMap[key], "#f0.#f1", "read_only_map", "user-1");
        }

        [Test]
        public void ConvertDictionaryKeyToKeyType()
        {
            var intKey = 7;
            var wrappedKey = new WrappedKey("user-1");

            ShouldVisit(x => x.LongMap[intKey], "#f0.#f1", "long_map", "7");
            ShouldVisit(x => x.Map[wrappedKey], "#f0.#f1", "map", "user-1");
        }

        [Test]
        public void UsePlaceholderForKeyInIndexExpression()
        {
            var parameter = Expression.Parameter(typeof(Entity), "x");
            var map = Expression.Property(parameter, nameof(Entity.Map));
            var body = Expression.Property(map, "Item", Expression.Constant("a = b, c"));

            ShouldVisit(Expression.Lambda<Func<Entity, object?>>(body, parameter), "#f0.#f1", "map", "a = b, c");
        }

        [Test]
        public void WriteListIndex()
        {
            var index = 2;

            ShouldVisit(x => x.List[1].Name, "#f0[1].#f1", "list", "name");
            ShouldVisit(x => x.List[index].Name, "#f0[2].#f1", "list", "name");
            ShouldVisit(x => x.Array[index].Name, "#f0[2].#f1", "array", "name");
        }

        [Test]
        public void ConvertIntegerArguments()
        {
            byte byteValue = 1;
            short shortValue = -2;
            var intValue = int.MinValue;
            var enumValue = DayOfWeek.Friday;

            ShouldVisit(x => x.LongMap[byteValue], "#f0.#f1", "long_map", "1");
            ShouldVisit(x => x.LongMap[shortValue], "#f0.#f1", "long_map", "-2");
            ShouldVisit(x => x.LongMap[intValue], "#f0.#f1", "long_map", "-2147483648");
            ShouldVisit(x => x.LongMap[(long) enumValue], "#f0.#f1", "long_map", "5");
            ShouldVisit(x => x.List[byteValue], "#f0[1]", "list");
            ShouldVisit(x => x.List[(int) enumValue], "#f0[5]", "list");
        }

        [Test]
        public void ThrowWhenIndexIsNotNumber()
        {
            var key = "key";

            Should.Throw<DdbException>(() => Visit(x => x.Document[key]));
        }

        [Test]
        public void ThrowWhenDictionaryKeyIsNull()
        {
            string? key = null;

            Should.Throw<DdbException>(() => Visit(x => x.Map[key!]));
        }

        [Test]
        public void ThrowWhenIndexerArgumentIsNotSupported()
        {
            Should.Throw<DdbException>(() => Visit(x => x.Map[GetKey()]));
            Should.Throw<DdbException>(() => Visit(x => x.Map[x.Name]));
        }

        [Test]
        public void ThrowWhenExpressionIsNotAttribute()
        {
            var name = "value";
            var item = new Item {Name = name};

            Should.Throw<DdbException>(() => Visit(x => name)).Message.ShouldContain("'name'");
            Should.Throw<DdbException>(() => Visit(x => item.Name)).Message.ShouldContain("'item'");
            Should.Throw<DdbException>(() => Visit(x => StaticKey)).Message.ShouldContain("'StaticKey'");
            Should.Throw<DdbException>(() => Visit(x => "value"));
            Should.Throw<DdbException>(() => Visit(x => 5));
        }

        private static string GetKey() => "key";

        private static void ShouldVisit(Expression<Func<Entity, object?>> expression, string expectedPath, params string[] expectedNames)
        {
            var visitor = Visit(expression);

            visitor.Builder.ToString().ShouldBe(expectedPath);
            visitor.CachedAttributeNames.ShouldBe(expectedNames);
        }

        private static DdbExpressionVisitor Visit(Expression<Func<Entity, object?>> expression)
        {
            var visitor = CreateVisitor();
            visitor.Visit<Entity>(expression);

            return visitor;
        }

        private static DdbExpressionVisitor CreateVisitor() => new DdbExpressionVisitor(new DynamoDbContextMetadata(Array.Empty<DdbConverter>()));

        private sealed class WrappedKey
        {
            private readonly string _value;

            public WrappedKey(string value) => _value = value;

            public static implicit operator string(WrappedKey key) => key._value;
        }

        private sealed class Entity
        {
            [DynamoDbProperty("name")]
            public string Name { get; set; } = "";

            [DynamoDbProperty("count")]
            public int Count { get; set; }

            public string NotMapped { get; set; } = "";

            [DynamoDbProperty("item")]
            public Item Item { get; set; } = new Item();

            [DynamoDbProperty("base_item")]
            public BaseItem BaseItem { get; set; } = new Item();

            [DynamoDbProperty("map")]
            public Dictionary<string, Item> Map { get; set; } = new Dictionary<string, Item>();

            [DynamoDbProperty("interface_map")]
            public IDictionary<string, Item> InterfaceMap { get; set; } = new Dictionary<string, Item>();

            [DynamoDbProperty("read_only_map")]
            public IReadOnlyDictionary<string, Item> ReadOnlyMap { get; set; } = new Dictionary<string, Item>();

            [DynamoDbProperty("long_map")]
            public Dictionary<long, string> LongMap { get; set; } = new Dictionary<long, string>();

            [DynamoDbProperty("list")]
            public List<Item> List { get; set; } = new List<Item>();

            [DynamoDbProperty("array")]
            public Item[] Array { get; set; } = System.Array.Empty<Item>();

            [DynamoDbProperty("document")]
            public Document Document { get; set; } = new Document();
        }

        private class BaseItem
        {
            [DynamoDbProperty("name")]
            public string Name { get; set; } = "";
        }

        private sealed class Item : BaseItem
        {
        }
    }
}
