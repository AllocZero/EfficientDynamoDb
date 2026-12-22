using System;
using EfficientDynamoDb.Internal.Extensions;

namespace EfficientDynamoDb.Internal.Signing.Utils
{
    /// <summary>
    /// Keeps the last formatted SigV4 timestamp. It only has a second precision, so all requests signed within the same second share it.
    /// </summary>
    /// <remarks>
    /// The second and its text are stored in a single immutable object that is replaced atomically, so concurrent requests can't see a mismatched pair.
    /// In the worst case, concurrent requests format the same timestamp more than once.
    /// </remarks>
    internal sealed class TimestampCache
    {
        private volatile Entry? _entry;

        public string GetOrFormat(DateTime timestamp)
        {
            var second = timestamp.Ticks / TimeSpan.TicksPerSecond;

            var entry = _entry;
            if (entry != null && entry.Second == second)
                return entry.Text;

            entry = new Entry(second, timestamp.ToIso8601BasicDateTime());
            _entry = entry;
            return entry.Text;
        }

        private sealed class Entry
        {
            public long Second { get; }

            public string Text { get; }

            public Entry(long second, string text)
            {
                Second = second;
                Text = text;
            }
        }
    }
}
