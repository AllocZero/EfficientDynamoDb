using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO.Hashing;
using System.Text;
using EfficientDynamoDb.Internal.Crc;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Crc
{
    /// <summary>
    /// Compares the port with the original implementation from System.IO.Hashing and with a simple bitwise implementation.
    /// </summary>
    [TestFixture]
    public class Crc32AlgorithmTests
    {
        private const int MaxLength = 1100; // Covers multiple iterations of 128, 64 and 16 byte blocks with every possible tail

        // Test cases of the original implementation. Expected values are little-endian hex strings.
        // https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.IO.Hashing/tests/Crc32Tests.cs
        private static IEnumerable<TestCaseData> OriginalTestCases()
        {
            yield return Create("Empty", Array.Empty<byte>(), "00000000");
            yield return Create("One", Convert.FromHexString("01"), "1BDF05A5");
            yield return Create("Zero-Residue", Convert.FromHexString("00000000"), "1CDF4421");
            yield return Create("Zero-InverseResidue", Convert.FromHexString("FFFFFFFF"), "FFFFFFFF");
            yield return Create("Self-test 123456789", Encoding.UTF8.GetBytes("123456789"), "2639F4CB");
            yield return Create("Self-test residue", Convert.FromHexString("3132333435363738392639F4CB"), "1CDF4421");
            yield return Create("Self-test inverse residue", Convert.FromHexString("313233343536373839D9C60B34"), "FFFFFFFF");
            yield return Create("The quick brown fox", Encoding.UTF8.GetBytes("The quick brown fox jumps over the lazy dog"), "39A34F41");
            // Test a multiple of 64 bytes for vector optimizations
            yield return Create("Lorem ipsum 128", Encoding.UTF8.GetBytes("Lorem ipsum dolor sit amet, consectetur adipiscing elit. Morbi quis iaculis nisl. Sed ornare sapien non nulla hendrerit viverra."), "931A6737");
            // Test a multiple of 64 bytes + 16 bytes for vector optimizations
            yield return Create("Lorem ipsum 144", Encoding.UTF8.GetBytes("Lorem ipsum dolor sit amet, consectetur adipiscing elit. Nulla libero est, semper in pharetra at, cursus id nulla. Class aptent taciti volutpat."), "2B719549");
            // Test data that is > 64 bytes but not a multiple of 16 for vector optimizations
            yield return Create("Lorem ipsum 1001", Encoding.UTF8.GetBytes("Lorem ipsum dolor sit amet, consectetur adipiscing elit. Integer ac urna vitae nibh sagittis porttitor et vel ante. Ut molestie sit amet velit ac mattis. Sed ullamcorper nunc non neque imperdiet, vehicula bibendum sapien efficitur. Vestibulum ante ipsum primis in faucibus orci luctus et ultrices posuere cubilia curae; Suspendisse potenti. Duis sem dui, malesuada non pharetra at, feugiat id mi. Nulla facilisi. Fusce a scelerisque magna. Ut leo justo, auctor quis nisi et, sollicitudin pretium odio. Sed eu nibh mollis, pretium lectus nec, posuere nulla. Morbi ac euismod purus. Morbi rhoncus leo est, at volutpat nunc pretium in. Aliquam erat volutpat. Curabitur eu lacus mollis, varius lectus ut, tincidunt eros. Nullam a velit hendrerit, euismod magna id, fringilla sem. Phasellus scelerisque hendrerit est, vel imperdiet enim auctor a. Aenean vel ultricies nunc. Suspendisse ac tincidunt urna. Nulla tempor dolor ut ligula accumsan, tempus auctor massa gravida. Aenean non odio et augue pellena."), "0464ED5F");

            static TestCaseData Create(string name, byte[] input, string expected) =>
                new TestCaseData(input, BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(expected))).SetArgDisplayNames(name);
        }

        [TestCaseSource(nameof(OriginalTestCases))]
        public void Compute_OriginalTestCase_ShouldMatch(byte[] input, uint expected)
        {
            Crc32Algorithm.Compute(input).ShouldBe(expected);
            Crc32.HashToUInt32(input).ShouldBe(expected);
        }

        [TestCaseSource(nameof(OriginalTestCases))]
        public void Append_OriginalTestCaseInChunks_ShouldMatch(byte[] input, uint expected)
        {
            foreach (var chunkSize in new[] {1, 7, 16, 64, 130})
            {
                var crc = 0u;
                var original = new Crc32();

                for (var i = 0; i < input.Length; i += chunkSize)
                {
                    var chunk = input.AsSpan(i, Math.Min(chunkSize, input.Length - i));
                    crc = Crc32Algorithm.Append(crc, chunk);
                    original.Append(chunk);

                    crc.ShouldBe(original.GetCurrentHashAsUInt32());
                }

                crc.ShouldBe(expected);
            }
        }

        [Test]
        public void Append_EmptySource_ShouldReturnSameValue() => Crc32Algorithm.Append(0xCBF43926, ReadOnlySpan<byte>.Empty).ShouldBe(0xCBF43926);

        [Test]
        public void Compute_EveryLengthAndAlignment_ShouldMatch()
        {
            var data = CreateData(MaxLength + 16);

            for (var offset = 0; offset < 16; offset++)
            {
                for (var length = 0; length <= MaxLength; length++)
                {
                    var source = data.AsSpan(offset, length);
                    var actual = Crc32Algorithm.Compute(source);

                    if (actual != ReferenceCrc32.Append(0, source) || actual != Crc32.HashToUInt32(source))
                        Assert.Fail($"Wrong checksum for offset {offset} and length {length}.");
                }
            }
        }

        [Test]
        public void Append_SplitAtEveryPosition_ShouldMatchSinglePass([Values(15, 16, 127, 128, 129, 1000)] int length)
        {
            var data = CreateData(length);
            var expected = ReferenceCrc32.Append(0, data);

            for (var split = 0; split <= length; split++)
            {
                var crc = Crc32Algorithm.Append(0, data.AsSpan(0, split));

                if (Crc32Algorithm.Append(crc, data.AsSpan(split)) != expected)
                    Assert.Fail($"Wrong checksum for length {length} split at {split}.");
            }
        }

        [Test]
        public void Compute_LargeInput_ShouldMatch([Values(16 * 1024, 1024 * 1024, 1024 * 1024 + 13)] int length)
        {
            var data = CreateData(length);
            var actual = Crc32Algorithm.Compute(data);

            actual.ShouldBe(ReferenceCrc32.Append(0, data));
            actual.ShouldBe(Crc32.HashToUInt32(data));
        }

        private static byte[] CreateData(int length)
        {
            var data = new byte[length];
            new Random(42).NextBytes(data);
            return data;
        }
    }
}
