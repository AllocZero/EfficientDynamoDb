using System.Runtime.InteropServices;
using System.Text;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.DocumentModel;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.IntegrationTests.DataPlane.PutItem;

// Request buffers are shared by the whole process, so a request from another fixture could overwrite the leaked data and hide a failure
[TestFixture, NonParallelizable]
public class PutItemWithFailingConverterShould
{
    private const string KeyPrefix = "effddb_tests-put_item-failing_converter";
    private const string Secret = "TOP-SECRET-VALUE";

    [Test]
    public async Task NotLeaveItemDataInSharedArrayPool()
    {
        var context = TestHelper.CreateContext();
        var item = new UserWithThrowingConverter
        {
            PartitionKey = $"{KeyPrefix}-pk",
            SortKey = $"{KeyPrefix}-sk",
            Secret = Secret,
            Rejected = "value"
        };

        await Should.ThrowAsync<InvalidOperationException>(() => context.PutItemAsync(item));

        // The buffer is already back in the shared ArrayPool, where any other code in the process can rent it
        CaptureBufferAndThrowConverter.HadSecret.ShouldBeTrue("the secret must be in the buffer before the failure, otherwise the test proves nothing");
        ContainsSecret(CaptureBufferAndThrowConverter.Buffer).ShouldBeFalse();
    }

    private static bool ContainsSecret(byte[]? buffer) => buffer.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Secret)) >= 0;

    /// <summary>
    /// Fails like any converter that rejects a value, which is enough to cause the issue.
    /// The buffer is captured only to check it afterwards, because renting from the pool again could return a different array.
    /// </summary>
    private sealed class CaptureBufferAndThrowConverter : DdbConverter<string>
    {
        public static byte[]? Buffer { get; private set; }

        public static bool HadSecret { get; private set; }

        public override string Read(in AttributeValue attributeValue) => attributeValue.AsString();

        public override AttributeValue Write(ref string value) => new StringAttributeValue(value);

        public override void Write(in DdbWriter writer, ref string value)
        {
            MemoryMarshal.TryGetArray<byte>(writer.BufferWriter.GetMemory(), out var segment);
            Buffer = segment.Array;
            HadSecret = ContainsSecret(Buffer);
            throw new InvalidOperationException("Converter rejected the value");
        }
    }

    [DynamoDbTable(TestHelper.TestTableName)]
    private sealed record UserWithThrowingConverter
    {
        [DynamoDbProperty("pk", DynamoDbAttributeType.PartitionKey)]
        public required string PartitionKey { get; init; }

        [DynamoDbProperty("sk", DynamoDbAttributeType.SortKey)]
        public required string SortKey { get; init; }

        [DynamoDbProperty("secret")]
        public required string Secret { get; init; }

        [DynamoDbProperty("rejected", typeof(CaptureBufferAndThrowConverter))]
        public required string Rejected { get; init; }
    }
}
