using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using EfficientDynamoDb.Internal;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Internal.Reader;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Reader;

[TestFixture]
public class JsonReaderDictionaryTests
{
    [Test]
    public void TryGetValue_HandlesShortLongResizedAndMissingKeys()
    {
        var dict = new JsonReaderDictionary<string>();
        for (var i = 0; i < 40; i++)
        {
            dict.Add($"k{i}", $"short_{i}");
            dict.Add($"long_attribute_name_{i:00}", $"long_{i}");
        }

        var json = Encoding.UTF8.GetBytes("{\"k0\":1,\"k39\":2,\"long_attribute_name_00\":3,\"long_attribute_name_39\":4,\"missing_key\":5}");
        var reader = new Utf8JsonReader(json);
        reader.Read(); // StartObject

        reader.Read(); // k0
        dict.TryGetValue(ref reader, out var val).ShouldBeTrue();
        val.ShouldBe("short_0");
        reader.Read();

        reader.Read(); // k39
        dict.TryGetValue(ref reader, out val).ShouldBeTrue();
        val.ShouldBe("short_39");
        reader.Read();

        reader.Read(); // long_attribute_name_00
        dict.TryGetValue(ref reader, out val).ShouldBeTrue();
        val.ShouldBe("long_0");
        reader.Read();

        reader.Read(); // long_attribute_name_39
        dict.TryGetValue(ref reader, out val).ShouldBeTrue();
        val.ShouldBe("long_39");
        reader.Read();

        reader.Read(); // missing_key
        dict.TryGetValue(ref reader, out val).ShouldBeFalse();
        val.ShouldBeNull();
    }

    [Test]
    public void KeysCache_InternsRepeatedKeysAndRespectsMaxLength()
    {
        using var cache = new KeysCache(8, 16);
        var json = Encoding.UTF8.GetBytes("{\"pk\":1,\"long_field_name\":2,\"pk\":3,\"long_field_name\":4}");
        var reader = new Utf8JsonReader(json);
        reader.Read(); // StartObject

        reader.Read();
        cache.TryGetOrAdd(ref reader, out var pk1).ShouldBeTrue();
        reader.Read();

        reader.Read();
        cache.TryGetOrAdd(ref reader, out var long1).ShouldBeTrue();
        reader.Read();

        reader.Read();
        cache.TryGetOrAdd(ref reader, out var pk2).ShouldBeTrue();
        reader.Read();

        reader.Read();
        cache.TryGetOrAdd(ref reader, out var long2).ShouldBeTrue();

        ReferenceEquals(pk1, pk2).ShouldBeTrue();
        ReferenceEquals(long1, long2).ShouldBeTrue();
    }

    [Test]
    public void HttpResponseHelpers_DetectGzipAndParseCrcHeader()
    {
        using var plain = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes("{}"))
        };
        plain.Headers.TryAddWithoutValidation("x-amz-crc32", "123456789");

        plain.IsGzipEncoded().ShouldBeFalse();
        plain.GetExpectedCrc().ShouldBe(123456789u);

        using var gzipped = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes("{}"))
        };
        gzipped.Content.Headers.ContentEncoding.Add("gzip");
        gzipped.Headers.TryAddWithoutValidation("x-amz-crc32", "123456789");

        gzipped.IsGzipEncoded().ShouldBeTrue();
        gzipped.GetExpectedCrc().ShouldBeNull();
    }
}
