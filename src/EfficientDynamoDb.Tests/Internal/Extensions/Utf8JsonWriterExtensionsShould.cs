using System;
using System.IO;
using System.Text;
using System.Text.Json;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Operations;
using EfficientDynamoDb.Operations.DescribeTable.Models.Enums;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Extensions;

[TestFixture]
public class Utf8JsonWriterExtensionsShould
{
    [TestCase(ShardIteratorType.Latest, "LATEST")]
    [TestCase(ShardIteratorType.TrimHorizon, "TRIM_HORIZON")]
    [TestCase(ShardIteratorType.AfterSequenceNumber, "AFTER_SEQUENCE_NUMBER")]
    [TestCase(StreamViewType.NewAndOldImages, "NEW_AND_OLD_IMAGES")]
    public void WriteEnumAsUpperSnakeCase<T>(T value, string expected) where T : struct, Enum
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteEnum("Key", value);
            writer.WriteEndObject();
        }

        // Compare the raw JSON, so that anything written after the enum name fails the test.
        Encoding.UTF8.GetString(stream.ToArray()).ShouldBe($"{{\"Key\":\"{expected}\"}}");
    }
}
