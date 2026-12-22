using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using EfficientDynamoDb.Internal.Extensions;
using EfficientDynamoDb.Internal.TypeParsers;

namespace EfficientDynamoDb.Internal.JsonConverters
{
    internal class DdbEnumJsonConverter<T> : JsonConverter<T> where T: struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // Escaped and segmented values never match cached names, so they are handled by the fallback below.
            if (UpperSnakeCaseEnumCache<T>.TryGetValue(reader.ValueSpan, out var value))
                return value;

            return EnumParser.ParseUpperSnakeCase<T>(reader.GetString());
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            if (UpperSnakeCaseEnumCache<T>.TryGetEncodedName(value, out var encodedName))
            {
                writer.WriteStringValue(encodedName);
                return;
            }

            var enumString = value.ToString();

            // Allocate enough space to account for new underscores.
            Span<char> buffer = stackalloc char[enumString.Length * 2];
            var charsWritten = enumString.ToUpperSnakeCaseAscii(buffer);

            writer.WriteStringValue(buffer[..charsWritten]);
        }
    }
}