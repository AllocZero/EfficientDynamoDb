using System;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Core;

namespace EfficientDynamoDb.Converters
{
    public readonly struct DdbWriter
    {
        public readonly Utf8JsonWriter JsonWriter;

        internal readonly PooledByteBufferWriter BufferWriter;

        internal DdbWriter(Utf8JsonWriter jsonJsonWriter, PooledByteBufferWriter bufferWriter)
        {
            JsonWriter = jsonJsonWriter;
            BufferWriter = bufferWriter;
        }

        public bool ShouldFlush => BufferWriter.ShouldFlush(JsonWriter);

        public ValueTask FlushAsync() => BufferWriter.FlushAsync(JsonWriter);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void WriteDdbNull()
        {
            JsonWriter.WriteStartObject();
            JsonWriter.WriteBoolean(DdbEncodedNames.Null, true);
            JsonWriter.WriteEndObject();
        }
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void WriteDdbString(string value)
        {
            JsonWriter.WriteStartObject();
            JsonWriter.WriteString(DdbEncodedNames.String, value);
            JsonWriter.WriteEndObject();
        }
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void WriteDdbBool(bool value)
        {
            JsonWriter.WriteStartObject();
            JsonWriter.WriteBoolean(DdbEncodedNames.Bool, value);
            JsonWriter.WriteEndObject();
        }
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void WriteDdbBinary(ReadOnlySpan<byte> value)
        {
            JsonWriter.WriteStartObject();
            JsonWriter.WriteBase64String(DdbEncodedNames.Binary, value);
            JsonWriter.WriteEndObject();
        }
    }
}