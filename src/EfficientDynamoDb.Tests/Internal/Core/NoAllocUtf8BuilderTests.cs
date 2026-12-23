using System;
using System.Linq;
using System.Text;
using EfficientDynamoDb.Internal.Core;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Core
{
    [TestFixture]
    public class NoAllocUtf8BuilderTests
    {
        [Test]
        public void Append_AnyInitialSize_ShouldMatchEncoding([Range(0, 80)] int initialSize)
        {
            var hash = Enumerable.Range(0, 32).Select(x => (byte) (x * 9)).ToArray();
            var expected = "text Zürich € 😀\nbytes" + Convert.ToHexString(hash).ToLowerInvariant() + "span";

            var builder = new NoAllocUtf8Builder(stackalloc byte[initialSize], true);
            try
            {
                // The second pass reuses the buffer after Clear
                for (var i = 0; i < 2; i++)
                {
                    builder.Clear();
                    builder.Append("text Zürich € 😀");
                    builder.Append('\n');
                    builder.Append("bytes"u8);
                    builder.AppendLowercaseHex(hash);
                    builder.Append("span".AsSpan());

                    builder.GetBuffer().ToArray().ShouldBe(Encoding.UTF8.GetBytes(expected));
                    builder.ToString().ShouldBe(expected);
                }
            }
            finally
            {
                builder.Dispose();
            }
        }

        [Test]
        public void Append_ResizeNotAllowed_ShouldThrowOnlyWhenFull()
        {
            Should.NotThrow(() => Append("12345678"));
            Should.Throw<InvalidOperationException>(() => Append("123456789"));
            Should.Throw<InvalidOperationException>(() => Append("1234567€"));

            static void Append(string value) => new NoAllocUtf8Builder(stackalloc byte[8], false).Append(value);
        }
    }
}
