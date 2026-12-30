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
    public class IndexerExpressionShould
    {
        private static readonly string StaticKey = "static-key";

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

        private static string GetKey() => "key";

        private static void ShouldVisit(Expression<Func<Entity, object?>> expression, string expectedPath, params string[] expectedNames)
        {
            var visitor = Visit(expression);

            visitor.Builder.ToString().ShouldBe(expectedPath);
            visitor.CachedAttributeNames.ShouldBe(expectedNames);
        }

        private static DdbExpressionVisitor Visit(Expression<Func<Entity, object?>> expression)
        {
            var visitor = new DdbExpressionVisitor(new DynamoDbContextMetadata(Array.Empty<DdbConverter>()));
            visitor.Visit<Entity>(expression);

            return visitor;
        }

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

        private sealed class Item
        {
            [DynamoDbProperty("name")]
            public string Name { get; set; } = "";
        }
    }
}
