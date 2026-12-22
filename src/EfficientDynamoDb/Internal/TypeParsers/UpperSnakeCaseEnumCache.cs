using System;
using System.Collections.Generic;
using System.Text.Json;
using EfficientDynamoDb.Internal.Extensions;

namespace EfficientDynamoDb.Internal.TypeParsers
{
    /// <summary>
    /// Caches UPPER_SNAKE_CASE names of all <typeparamref name="TEnum"/> members.
    /// </summary>
    /// <remarks>
    /// DynamoDB enums only have a handful of members, so a linear scan is about as fast as a dictionary and is cheaper to initialize. <br/>
    /// This cache can be replaced with source generated switches, which parse a few nanoseconds faster and need no initialization.
    /// </remarks>
    internal static class UpperSnakeCaseEnumCache<TEnum> where TEnum : struct, Enum
    {
        private static readonly TEnum[] Values = Enum.GetValues<TEnum>();
        private static readonly string[] Names = Array.ConvertAll(Values, GetUpperSnakeCaseName);
        private static readonly JsonEncodedText[] EncodedNames = Array.ConvertAll(Names, name => JsonEncodedText.Encode(name));
        private static readonly byte[][] Utf8Names = Array.ConvertAll(EncodedNames, name => name.EncodedUtf8Bytes.ToArray());

        public static bool TryGetValue(string name, out TEnum value)
        {
            var names = Names;
            for (var i = 0; i < names.Length; i++)
            {
                if (names[i] != name)
                    continue;

                value = Values[i];
                return true;
            }

            value = default;
            return false;
        }

        public static bool TryGetValue(ReadOnlySpan<byte> utf8Name, out TEnum value)
        {
            var names = Utf8Names;
            for (var i = 0; i < names.Length; i++)
            {
                if (!utf8Name.SequenceEqual(names[i]))
                    continue;

                value = Values[i];
                return true;
            }

            value = default;
            return false;
        }

        public static bool TryGetEncodedName(TEnum value, out JsonEncodedText encodedName)
        {
            var values = Values;
            for (var i = 0; i < values.Length; i++)
            {
                if (!EqualityComparer<TEnum>.Default.Equals(values[i], value))
                    continue;

                encodedName = EncodedNames[i];
                return true;
            }

            encodedName = default;
            return false;
        }

        private static string GetUpperSnakeCaseName(TEnum value)
        {
            var name = value.ToString();
            Span<char> buffer = stackalloc char[name.Length * 2]; // Allocate enough space to account for new underscores
            var charsWritten = name.ToUpperSnakeCaseAscii(buffer);

            return new string(buffer[..charsWritten]);
        }
    }
}
