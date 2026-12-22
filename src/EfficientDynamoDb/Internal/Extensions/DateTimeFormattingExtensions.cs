using System;
using System.Globalization;
using System.Threading;
using EfficientDynamoDb.Internal.Constants;

namespace EfficientDynamoDb.Internal.Extensions
{
    internal static class DateTimeFormattingExtensions
    {
        private sealed class CachedIsoDateTime
        {
            public readonly long Seconds;
            public readonly string Formatted;

            public CachedIsoDateTime(long seconds, string formatted)
            {
                Seconds = seconds;
                Formatted = formatted;
            }
        }

        private static CachedIsoDateTime? _cachedDateTime;

        public static string ToIso8601BasicDateTime(this DateTime dateTime)
        {
            var seconds = dateTime.Ticks / TimeSpan.TicksPerSecond;
            var cached = Volatile.Read(ref _cachedDateTime);
            if (cached != null && cached.Seconds == seconds)
                return cached.Formatted;

            var formatted = FormatIso8601BasicDateTime(dateTime);
            Volatile.Write(ref _cachedDateTime, new CachedIsoDateTime(seconds, formatted));
            return formatted;
        }

        public static string ToIso8601BasicDate(this DateTime dateTime) =>
            dateTime.ToString(DateTimeFormats.Iso8601BasicDateFormat, CultureInfo.InvariantCulture);

        private static string FormatIso8601BasicDateTime(DateTime dt)
        {
            return string.Create(16, dt, static (span, d) =>
            {
                WriteFourDigits(span, 0, d.Year);
                WriteTwoDigits(span, 4, d.Month);
                WriteTwoDigits(span, 6, d.Day);
                span[8] = 'T';
                WriteTwoDigits(span, 9, d.Hour);
                WriteTwoDigits(span, 11, d.Minute);
                WriteTwoDigits(span, 13, d.Second);
                span[15] = 'Z';
            });
        }

        private static void WriteFourDigits(Span<char> span, int offset, int value)
        {
            var div100 = Math.DivRem(value, 100, out var rem100);
            WriteTwoDigits(span, offset, div100);
            WriteTwoDigits(span, offset + 2, rem100);
        }

        private static void WriteTwoDigits(Span<char> span, int offset, int value)
        {
            var div10 = Math.DivRem(value, 10, out var rem10);
            span[offset] = (char) ('0' + div10);
            span[offset + 1] = (char) ('0' + rem10);
        }
    }
}
