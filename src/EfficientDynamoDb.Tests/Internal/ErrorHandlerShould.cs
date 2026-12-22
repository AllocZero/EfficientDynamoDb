using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Internal;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal;

[TestFixture]
public class ErrorHandlerShould
{
    private readonly DynamoDbContextMetadata _metadata = new(Array.Empty<DdbConverter>());

    [Test]
    public async Task ParsePlainJsonBadRequestError()
    {
        var json = "{\"__type\":\"com.amazonaws.dynamodb.v20120810#ValidationException\",\"message\":\"Invalid request\"}";
        var response = CreateResponse(HttpStatusCode.BadRequest, Encoding.UTF8.GetBytes(json), addGzipHeader: false);

        var ex = await ErrorHandler.ProcessErrorAsync(_metadata, response);

        ex.ShouldBeOfType<ValidationException>();
        ex.Message.ShouldBe("Invalid request");
    }

    [Test]
    public async Task ParseUncompressedErrorWithLyingGzipHeader()
    {
        var json = "{\"__type\":\"com.amazonaws.dynamodb.v20120810#ProvisionedThroughputExceededException\",\"message\":\"Throttled\"}";
        var response = CreateResponse(HttpStatusCode.BadRequest, Encoding.UTF8.GetBytes(json), addGzipHeader: true);

        var ex = await ErrorHandler.ProcessErrorAsync(_metadata, response);

        ex.ShouldBeOfType<ProvisionedThroughputExceededException>();
        ex.Message.ShouldBe("Throttled");
    }

    [Test]
    public async Task ParseActuallyGzipCompressedError()
    {
        var json = "{\"__type\":\"com.amazonaws.dynamodb.v20120810#ConditionalCheckFailedException\",\"message\":\"Condition failed\",\"Item\":{\"pk\":{\"S\":\"pk_1\"}}}";
        var compressed = CompressGzip(Encoding.UTF8.GetBytes(json));
        var response = CreateResponse(HttpStatusCode.BadRequest, compressed, addGzipHeader: true);

        var ex = await ErrorHandler.ProcessErrorAsync(_metadata, response);

        var ccfe = ex.ShouldBeOfType<ConditionalCheckFailedException>();
        ccfe.Message.ShouldBe("Condition failed");
        ccfe.Item.ShouldNotBeNull();
        ccfe.Item!["pk"].AsString().ShouldBe("pk_1");
    }

    [Test]
    public async Task ParseTransactionCanceledExceptionReasons()
    {
        var json = "{\"__type\":\"com.amazonaws.dynamodb.v20120810#TransactionCanceledException\",\"message\":\"Transaction cancelled\",\"CancellationReasons\":[{\"Code\":\"ConditionalCheckFailed\",\"Message\":\"Failed\"},{\"Code\":\"None\"}]}";
        var response = CreateResponse(HttpStatusCode.BadRequest, Encoding.UTF8.GetBytes(json), addGzipHeader: false);

        var ex = await ErrorHandler.ProcessErrorAsync(_metadata, response);

        var tce = ex.ShouldBeOfType<TransactionCanceledException>();
        tce.Message.ShouldBe("Transaction cancelled");
        tce.CancellationReasons.Count.ShouldBe(2);
        tce.CancellationReasons[0].Code.ShouldBe("ConditionalCheckFailed");
        tce.CancellationReasons[1].Code.ShouldBe("None");
    }

    [Test]
    public async Task HandleServiceUnavailableWithoutReadingBody()
    {
        var response = CreateResponse(HttpStatusCode.ServiceUnavailable, Array.Empty<byte>(), addGzipHeader: false);

        var ex = await ErrorHandler.ProcessErrorAsync(_metadata, response);

        ex.ShouldBeOfType<ServiceUnavailableException>();
    }

    private static HttpResponseMessage CreateResponse(HttpStatusCode statusCode, byte[] body, bool addGzipHeader)
    {
        var content = new ByteArrayContent(body);
        if (addGzipHeader)
            content.Headers.ContentEncoding.Add("gzip");

        return new HttpResponseMessage(statusCode)
        {
            Content = content
        };
    }

    private static byte[] CompressGzip(byte[] input)
    {
        using var output = new MemoryStream();
        using (var gz = new GZipStream(output, CompressionMode.Compress, leaveOpen: true))
            gz.Write(input, 0, input.Length);
        return output.ToArray();
    }
}
