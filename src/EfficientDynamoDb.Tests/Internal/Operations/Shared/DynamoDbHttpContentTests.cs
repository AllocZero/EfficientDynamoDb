using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using EfficientDynamoDb.DocumentModel;
using EfficientDynamoDb.Internal.Operations.GetItem;
using EfficientDynamoDb.Operations.GetItem;
using EfficientDynamoDb.Operations.Shared;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Operations.Shared;

[TestFixture]
public class DynamoDbHttpContentTests
{
    [Test]
    public async Task GetSerializedContentAsync_ProducesValidJsonAndSupportsRepeatedReads()
    {
        var request = new GetItemRequest
        {
            TableName = "test_table",
            Key = new PrimaryKey("pk", new StringAttributeValue("pk_1"), "sk", new StringAttributeValue("sk_1")),
            ConsistentRead = true
        };

        using var content = new GetItemHttpContent(request, null, "pk", "sk");

        var first = await content.GetSerializedContentAsync();
        var second = await content.GetSerializedContentAsync();

        second.Span.SequenceEqual(first.Span).ShouldBeTrue();
        content.Headers.ContentLength.ShouldBe(first.Length);
        content.Headers.ContentType!.MediaType.ShouldBe("application/x-amz-json-1.0");

        // Verify CopyToAsync / SerializeToStreamAsync outputs the exact same bytes (including on retries)
        using var ms1 = new MemoryStream();
        await content.CopyToAsync(ms1);
        ms1.ToArray().ShouldBe(first.ToArray());

        using var ms2 = new MemoryStream();
        await content.CopyToAsync(ms2);
        ms2.ToArray().ShouldBe(first.ToArray());

        // Verify ReadAsStreamAsync after GetSerializedContentAsync returns the exact same bytes
        await using var stream = await content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var json = await reader.ReadToEndAsync();
        json.ShouldBe(Encoding.UTF8.GetString(first.Span));
    }

    [Test]
    public async Task ReadAsStreamAsync_ReturnsFullBodyOnEveryAttempt()
    {
        using var content = CreateContent();
        var expected = (await content.GetSerializedContentAsync()).ToArray();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            // A custom handler that reads the body without rewinding it
            using var body = new MemoryStream();
            await (await content.ReadAsStreamAsync()).CopyToAsync(body);
            body.ToArray().ShouldBe(expected);

            await content.CopyToAsync(Stream.Null);
        }
    }

    [Test]
    public async Task CopyToAsync_SendsFullBodyWhenReadStreamIsDisposed()
    {
        using var content = CreateContent();
        var expected = (await content.GetSerializedContentAsync()).ToArray();

        await (await content.ReadAsStreamAsync()).DisposeAsync();

        using var sent = new MemoryStream();
        await content.CopyToAsync(sent);
        sent.ToArray().ShouldBe(expected);
    }

    [Test]
    public async Task GetSerializedContentAsync_SetsContentLengthHeader()
    {
        using var content = CreateContent();
        var body = await content.GetSerializedContentAsync();

        // NonValidated doesn't compute the header, so it's only here if it was set before the send
        content.Headers.NonValidated["Content-Length"].ToString().ShouldBe(body.Length.ToString());
    }

    private static GetItemHttpContent CreateContent() => new(new GetItemRequest
    {
        TableName = "test_table",
        Key = new PrimaryKey("pk", new StringAttributeValue("pk_1"), "sk", new StringAttributeValue("sk_1"))
    }, null, "pk", "sk");
}
