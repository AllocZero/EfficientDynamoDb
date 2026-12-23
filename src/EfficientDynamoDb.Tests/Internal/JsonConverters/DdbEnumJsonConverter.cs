using System;
using System.Buffers;
using System.Text;
using System.Text.Json;
using EfficientDynamoDb.Internal.JsonConverters;
using EfficientDynamoDb.Internal.TypeParsers;
using EfficientDynamoDb.Operations;
using EfficientDynamoDb.Operations.DescribeTable.Models.Enums;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.JsonConverters
{
    [TestFixture]
    public class DdbEnumJsonConverter
    {
        private readonly JsonSerializerOptions _options = new JsonSerializerOptions
            { Converters = { new DdbEnumJsonConverterFactory() } };

        [TestCase(KeyType.Hash, "HASH")]
        [TestCase(SseType.Kms, "KMS")]
        [TestCase(StreamViewType.NewAndOldImages, "NEW_AND_OLD_IMAGES")]
        [TestCase(StreamViewType.KeysOnly, "KEYS_ONLY")]
        public void EnumDeserializationTest<T>(T enumValue, string jsonValue) where T : struct, Enum
        {
            var json = $"\"{jsonValue}\"";

            var result = JsonSerializer.Deserialize<T>(json, _options);
            result.ShouldBe(enumValue);
        }

        [TestCase(KeyType.Hash, "HASH")]
        [TestCase(SseType.Kms, "KMS")]
        [TestCase(StreamViewType.NewAndOldImages, "NEW_AND_OLD_IMAGES")]
        [TestCase(StreamViewType.KeysOnly, "KEYS_ONLY")]
        public void EnumSerializationTest<T>(T enumValue, string expectedJsonValue) where T : struct, Enum
        {
            var result = JsonSerializer.Serialize(enumValue, _options);
            var expectedJson = $"\"{expectedJsonValue}\"";

            result.ShouldBe(expectedJson);
        }

        [TestCase(TableStatus.InaccessibleEncryptionCredentials, "INACCESSIBLE_ENCRYPTION_CREDENTIALS")]
        [TestCase(ReplicaStatus.RegionDisabled, "REGION_DISABLED")]
        [TestCase(BillingMode.PayPerRequest, "PAY_PER_REQUEST")]
        [TestCase(EventName.Modify, "MODIFY")]
        [TestCase(ShardIteratorType.AfterSequenceNumber, "AFTER_SEQUENCE_NUMBER")]
        [TestCase(StreamViewType.Undefined, "UNDEFINED")]
        public void EnumRoundTripTest<T>(T enumValue, string name) where T : struct, Enum
        {
            JsonSerializer.Serialize(enumValue, _options).ShouldBe($"\"{name}\"");
            JsonSerializer.Deserialize<T>($"\"{name}\"", _options).ShouldBe(enumValue);
            EnumParser.ParseUpperSnakeCase<T>(name).ShouldBe(enumValue);
        }

        [TestCase("\"keys_only\"", StreamViewType.KeysOnly, TestName = "Lowercase name")]
        [TestCase("\"KeysOnly\"", StreamViewType.KeysOnly, TestName = "Pascal case name")]
        [TestCase("\"KEYS\\u005FONLY\"", StreamViewType.KeysOnly, TestName = "Escaped name")]
        [TestCase("\"KEYS_ONLY_\"", StreamViewType.KeysOnly, TestName = "Trailing underscore")]
        [TestCase("\"KEYS_ONL\"", StreamViewType.Undefined, TestName = "Name prefix")]
        [TestCase("\"SOME_NEW_VALUE\"", StreamViewType.Undefined, TestName = "Unknown name")]
        [TestCase("\"\"", StreamViewType.Undefined, TestName = "Empty string")]
        [TestCase("null", StreamViewType.Undefined, TestName = "Null")]
        public void NonCanonicalValueDeserializationTest(string json, StreamViewType expected)
        {
            JsonSerializer.Deserialize<StreamViewType>(json, _options).ShouldBe(expected);
        }

        [Test]
        public void SegmentedValueDeserializationTest()
        {
            var json = Encoding.UTF8.GetBytes("\"KEYS_ONLY\"");
            var first = new Segment(json.AsMemory(0, 4), null);
            var last = new Segment(json.AsMemory(4), first);
            var reader = new Utf8JsonReader(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));

            JsonSerializer.Deserialize<StreamViewType>(ref reader, _options).ShouldBe(StreamViewType.KeysOnly);
        }

        [Test]
        public void UndefinedValueSerializationTest()
        {
            JsonSerializer.Serialize((StreamViewType)999, _options).ShouldBe("\"999\"");
        }

        private sealed class Segment : ReadOnlySequenceSegment<byte>
        {
            public Segment(ReadOnlyMemory<byte> memory, Segment? previous)
            {
                Memory = memory;
                if (previous == null)
                    return;

                RunningIndex = previous.RunningIndex + previous.Memory.Length;
                previous.Next = this;
            }
        }
    }
}