using System;
using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace EfficientDynamoDb.Internal.Core
{
    /// <summary>
    /// UTF-8 counterpart of the <see cref="NoAllocStringBuilder"/> for the text that is only needed as bytes, e.g. for hashing.
    /// </summary>
    [StructLayout(LayoutKind.Auto)]
    internal ref struct NoAllocUtf8Builder
    {
        public const int MaxStackAllocSize = 512;

        // Two characters for every byte value. Convert.TryToHexStringLower can replace it once .NET 8 is not supported.
        private static readonly byte[] LowercaseHexPairs = CreateLowercaseHexPairs();

        private Span<byte> _buffer;
        private readonly bool _allowResize;
        private byte[]? _pooledBuffer;
        private int _index;

        public NoAllocUtf8Builder(in Span<byte> initialBuffer, bool allowResize)
        {
            _buffer = initialBuffer;
            _allowResize = allowResize;
            _pooledBuffer = null;
            _index = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ReadOnlySpan<byte> GetBuffer() => _buffer.Slice(0, _index);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Append(scoped ReadOnlySpan<byte> utf8Value)
        {
            if (utf8Value.Length > _buffer.Length - _index)
                Resize(_index + utf8Value.Length);

            utf8Value.CopyTo(_buffer.Slice(_index));
            _index += utf8Value.Length;
        }

        public void Append(scoped ReadOnlySpan<char> value)
        {
            // Every character needs at least one byte. Checking it first is cheaper than a failed conversion, which allocates.
            if (value.Length > _buffer.Length - _index || !Encoding.UTF8.TryGetBytes(value, _buffer.Slice(_index), out var bytesWritten))
            {
                Resize(_index + Encoding.UTF8.GetByteCount(value));
                bytesWritten = Encoding.UTF8.GetBytes(value, _buffer.Slice(_index));
            }

            _index += bytesWritten;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Append(string value) => Append(value.AsSpan());

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Append(char asciiValue)
        {
            Debug.Assert(char.IsAscii(asciiValue), "Only ASCII characters can be written as a single byte.");

            if (_index == _buffer.Length)
                Resize(_index + 1);

            _buffer[_index++] = (byte) asciiValue;
        }

        public void AppendLowercaseHex(scoped ReadOnlySpan<byte> value)
        {
            var hexLength = value.Length * 2;
            if (hexLength > _buffer.Length - _index)
                Resize(_index + hexLength);

            var pairs = MemoryMarshal.Cast<byte, ushort>(LowercaseHexPairs);
            var destination = MemoryMarshal.Cast<byte, ushort>(_buffer.Slice(_index, hexLength));
            for (var i = 0; i < value.Length && i < destination.Length; i++)
                destination[i] = pairs[value[i]];

            _index += hexLength;
        }

        private void Resize(int minSize)
        {
            if (!_allowResize)
                throw new InvalidOperationException("Buffer reached max allowed size and can't be resized.");

            var newBuffer = ArrayPool<byte>.Shared.Rent(Math.Max(minSize, _buffer.Length * 2));
            _buffer.Slice(0, _index).CopyTo(newBuffer);

            ReturnPooledBuffer();
            _buffer = _pooledBuffer = newBuffer;
        }

        public void Clear()
        {
            _index = 0;
        }

        public void Dispose() => ReturnPooledBuffer();

        private void ReturnPooledBuffer()
        {
            if (_pooledBuffer == null)
                return;

            _pooledBuffer.AsSpan().Clear();
            ArrayPool<byte>.Shared.Return(_pooledBuffer);
            _pooledBuffer = null;
        }

        private static byte[] CreateLowercaseHexPairs()
        {
            const string alphabet = "0123456789abcdef";

            var pairs = new byte[512];
            for (var i = 0; i < 256; i++)
            {
                pairs[i * 2] = (byte) alphabet[i >> 4];
                pairs[i * 2 + 1] = (byte) alphabet[i & 0xF];
            }

            return pairs;
        }

        public override string ToString() => Encoding.UTF8.GetString(GetBuffer());
    }
}
