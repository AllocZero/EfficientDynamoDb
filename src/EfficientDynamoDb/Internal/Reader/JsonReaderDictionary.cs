// ==++==
// 
//   Copyright (c) Microsoft Corporation.  All rights reserved.
// 
// ==--==

using System;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace EfficientDynamoDb.Internal.Reader
{
    public class JsonReaderDictionary<TValue> where TValue : class
    {
        private const ulong FibonacciMultiplier = 11400714819323198485UL;

        private struct Entry
        {
            public ulong HashCode;
            public int Next;
            public byte[] Key;
            public TValue Value;
        }

        private int[] _buckets;
        private Entry[] _entries;
        private int _count;
        private int _shift;

        public JsonReaderDictionary()
        {
            const int size = 16;

            _buckets = new int[size];
            _buckets.AsSpan().Fill(-1);
            _shift = 64 - BitOperations.TrailingZeroCount(size);
            _entries = new Entry[size];
            _count = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetBucketIndex(ulong hashCode, int shift) => (int) (((hashCode ^ (hashCode >> 32)) * FibonacciMultiplier) >> shift);

        public void Add(string key, TValue value)
        {
            var bytes = Encoding.UTF8.GetBytes(key);
            var hashCode = KeysCache.GetKey(bytes);

            if (_count == _entries.Length)
                Resize(_entries.Length * 2);

            var targetBucket = GetBucketIndex(hashCode, _shift);
            var index = _count++;

            ref var entry = ref _entries[index];
            entry.HashCode = hashCode;
            entry.Next = _buckets[targetBucket];
            entry.Key = bytes;
            entry.Value = value;
            _buckets[targetBucket] = index;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetValue(ref Utf8JsonReader reader, [NotNullWhen(true)] out TValue? value)
        {
            var valueSpan = reader.ValueSpan;
            var hashCode = KeysCache.GetKey(valueSpan);
            var targetBucket = GetBucketIndex(hashCode, _shift);
            var entries = _entries;

            for (var i = _buckets[targetBucket]; i >= 0; i = entries[i].Next)
            {
                ref var entry = ref entries[i];
                if (entry.HashCode == hashCode && (valueSpan.Length <= 7 || reader.ValueTextEquals(entry.Key)))
                {
                    value = entry.Value;
                    return true;
                }
            }

            value = null;
            return false;
        }

        private void Resize(int newSize)
        {
            var oldEntries = _entries;

            _buckets = new int[newSize];
            _buckets.AsSpan().Fill(-1);
            _entries = new Entry[newSize];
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
        }
    }
}
