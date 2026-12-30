using System;
using System.IO;
using System.Text;
using System.Text.Json;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Internal.Converters.Documents;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Converters;

[TestFixture]
public class DocumentDdbConverterShould
{
    [Test]
    public void WriteMapWithAttributeType()
    {
        var document = new Document
        {
            ["name"] = "a",
            ["nested"] = new Document { ["count"] = 1 }
        };

        Write(document).ShouldBe("""{"M":{"name":{"S":"a"},"nested":{"M":{"count":{"N":"1"}}}}}""");
    }

    [Test]
    public void WriteEmptyMapWithAttributeType() => Write(new Document()).ShouldBe("""{"M":{}}""");

    [Test]
    public void WriteNull() => Write(null).ShouldBe("""{"NULL":true}""");

    private static string Write(Document? document)
    {
        using var stream = new MemoryStream();
        using (var jsonWriter = new Utf8JsonWriter(stream))
        {
            var writer = new DdbWriter(jsonWriter, null!);
            new DocumentDdbConverter().Write(in writer, ref document);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
