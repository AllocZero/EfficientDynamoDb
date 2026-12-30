// ==++==
// 
//   Copyright (c) Microsoft Corporation.  All rights reserved.
// 
// ==--==

using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace EfficientDynamoDb.Internal.Reader
{
    internal struct KeysCache : IDisposable
    {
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
            _shift = JsonNameHash.GetShift(size);
            _entries = ArrayPool<Entry>.Shared.Rent(size);
            _count = 0;
            IsInitialized = true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetOrAdd(ref Utf8JsonReader reader, out string? value)
        {
            var valueSpan = reader.ValueSpan;
            var hashCode = JsonNameHash.GetKey(valueSpan);
            var targetBucket = JsonNameHash.GetBucketIndex(hashCode, _shift);
            var entries = _entries!;

            for (var i = _buckets![targetBucket]; i >= 0; i = entries[i].Next)
            {
                ref var entry = ref entries[i];
                if (entry.HashCode == hashCode && (JsonNameHash.IsFullNameInKey(valueSpan) || reader.ValueTextEquals(entry.Value)))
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
                targetBucket = JsonNameHash.GetBucketIndex(hashCode, _shift);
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
            _shift = JsonNameHash.GetShift(newSize);

            oldEntries.AsSpan(0, _count).CopyTo(_entries);

            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].HashCode == 0)
                    continue;

                var bucket = JsonNameHash.GetBucketIndex(_entries[i].HashCode, _shift);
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
    }
}
