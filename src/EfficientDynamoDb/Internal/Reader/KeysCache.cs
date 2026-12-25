// ==++==
// 
//   Copyright (c) Microsoft Corporation.  All rights reserved.
// 
// ==--==

using System;
using System.Buffers;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace EfficientDynamoDb.Internal.Reader
{
    internal struct KeysCache : IDisposable
    {
        private const ulong FibonacciMultiplier = 11400714819323198485UL;

        private readonly int _maxCacheLength;

        private struct Entry
        {
            public ulong HashCode;
            public int Next;
            public string Value;
        }

        private int[]? _buckets;
        private Entry[]? _entries;
        private int _count;
        private int _bucketCount;
        private int _shift;

        public readonly bool IsInitialized;

        public KeysCache(int capacity, int maxCacheLength)
        {
            var size = (int) BitOperations.RoundUpToPowerOf2((uint) Math.Max(capacity, 8));
            _maxCacheLength = maxCacheLength;
            _buckets = ArrayPool<int>.Shared.Rent(size);
            _buckets.AsSpan(0, size).Fill(-1);
            _bucketCount = size;
            _shift = 64 - BitOperations.TrailingZeroCount(size);
            _entries = ArrayPool<Entry>.Shared.Rent(size);
            _count = 0;
            IsInitialized = true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetBucketIndex(ulong hashCode, int shift) => (int) (((hashCode ^ (hashCode >> 32)) * FibonacciMultiplier) >> shift);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetOrAdd(ref Utf8JsonReader reader, out string? value)
        {
            var valueSpan = reader.ValueSpan;
            var hashCode = GetKey(valueSpan);
            var targetBucket = GetBucketIndex(hashCode, _shift);
            var entries = _entries!;

            for (var i = _buckets![targetBucket]; i >= 0; i = entries[i].Next)
            {
                ref var entry = ref entries[i];
                if (entry.HashCode == hashCode && (valueSpan.Length <= 7 || reader.ValueTextEquals(entry.Value)))
                {
                    value = entry.Value;
                    return true;
                }
            }

            if (_count == _bucketCount)
            {
                var newSize = _bucketCount * 2;
                if (newSize > _maxCacheLength)
                {
                    value = null;
                    return false;
                }

                Resize(newSize);
                entries = _entries!;
                targetBucket = GetBucketIndex(hashCode, _shift);
            }

            var index = _count++;

            ref var newEntry = ref entries[index];
            newEntry.HashCode = hashCode;
            newEntry.Next = _buckets[targetBucket];
            newEntry.Value = value = reader.GetString()!;
            _buckets[targetBucket] = index;

            return true;
        }

        private void Resize(int newSize)
        {
            var oldBuckets = _buckets!;
            var oldEntries = _entries!;

            _buckets = ArrayPool<int>.Shared.Rent(newSize);
            _buckets.AsSpan(0, newSize).Fill(-1);
            _entries = ArrayPool<Entry>.Shared.Rent(newSize);
            _bucketCount = newSize;
            _shift = 64 - BitOperations.TrailingZeroCount(newSize);

            oldEntries.AsSpan(0, _count).CopyTo(_entries);

            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].HashCode == 0)
                    continue;

                var bucket = GetBucketIndex(_entries[i].HashCode, _shift);
                _entries[i].Next = _buckets[bucket];
                _buckets[bucket] = i;
            }

            oldEntries.AsSpan(0, _count).Clear();
            ArrayPool<int>.Shared.Return(oldBuckets);
            ArrayPool<Entry>.Shared.Return(oldEntries);
        }

        public void Dispose()
        {
            _entries.AsSpan(0, _count).Clear();
            ArrayPool<int>.Shared.Return(_buckets!);
            ArrayPool<Entry>.Shared.Return(_entries!);

            _buckets = null;
            _entries = null;
        }

        /// <summary>
        /// Get a key from the property name.
        /// The key consists of the first 7 bytes of the property name and then the length.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong GetKey(ReadOnlySpan<byte> name)
        {
            ulong key;

            ref byte reference = ref MemoryMarshal.GetReference(name);
            int length = name.Length;

            if (length > 7)
            {
                key = Unsafe.ReadUnaligned<ulong>(ref reference) & 0x00ffffffffffffffL;
                key |= (ulong) Math.Min(length, 0xff) << 56;
            }
            else
            {
                key =
                    length > 5 ? Unsafe.ReadUnaligned<uint>(ref reference) | (ulong) Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref reference, 4)) << 32 :
                    length > 3 ? Unsafe.ReadUnaligned<uint>(ref reference) :
                    length > 1 ? Unsafe.ReadUnaligned<ushort>(ref reference) : 0UL;
                key |= (ulong) length << 56;

                if ((length & 1) != 0)
                {
                    var offset = length - 1;
                    key |= (ulong) Unsafe.Add(ref reference, offset) << (offset * 8);
                }
            }

            const int BitsInByte = 8;
            Debug.Assert(
                (name.Length < 1 || name[0] == ((key & ((ulong) 0xFF << BitsInByte * 0)) >> BitsInByte * 0)) &&
                (name.Length < 2 || name[1] == ((key & ((ulong) 0xFF << BitsInByte * 1)) >> BitsInByte * 1)) &&
                (name.Length < 3 || name[2] == ((key & ((ulong) 0xFF << BitsInByte * 2)) >> BitsInByte * 2)) &&
                (name.Length < 4 || name[3] == ((key & ((ulong) 0xFF << BitsInByte * 3)) >> BitsInByte * 3)) &&
                (name.Length < 5 || name[4] == ((key & ((ulong) 0xFF << BitsInByte * 4)) >> BitsInByte * 4)) &&
                (name.Length < 6 || name[5] == ((key & ((ulong) 0xFF << BitsInByte * 5)) >> BitsInByte * 5)) &&
                (name.Length < 7 || name[6] == ((key & ((ulong) 0xFF << BitsInByte * 6)) >> BitsInByte * 6)) &&
                (name.Length >= 0xFF || (key & ((ulong) 0xFF << BitsInByte * 7)) >> BitsInByte * 7 == (ulong) name.Length) &&
                (name.Length < 0xFF || (key & ((ulong) 0xFF << BitsInByte * 7)) >> BitsInByte * 7 == 0xFF));

            return key;
        }
    }
}
