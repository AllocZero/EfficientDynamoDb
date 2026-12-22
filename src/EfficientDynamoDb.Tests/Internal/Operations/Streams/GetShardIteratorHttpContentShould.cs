using System.Threading.Tasks;
using EfficientDynamoDb.Internal.Operations.Streams;
using EfficientDynamoDb.Operations;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Operations.Streams;

[TestFixture]
public class GetShardIteratorHttpContentShould
{
    [TestCase(ShardIteratorType.AtSequenceNumber, "AT_SEQUENCE_NUMBER")]
    [TestCase(ShardIteratorType.AfterSequenceNumber, "AFTER_SEQUENCE_NUMBER")]
    [TestCase(ShardIteratorType.TrimHorizon, "TRIM_HORIZON")]
    [TestCase(ShardIteratorType.Latest, "LATEST")]
    public async Task WriteExpectedRequestBody(ShardIteratorType type, string expectedType)
    {
        using var content = new GetShardIteratorHttpContent(new GetShardIteratorRequest
        {
            StreamArn = "stream-arn",
            ShardId = "shard-id",
            ShardIteratorType = type,
            SequenceNumber = "123"
        });

        var body = await content.ReadAsStringAsync();

        body.ShouldBe($"{{\"StreamArn\":\"stream-arn\",\"ShardId\":\"shard-id\",\"ShardIteratorType\":\"{expectedType}\",\"SequenceNumber\":\"123\"}}");
    }
}
