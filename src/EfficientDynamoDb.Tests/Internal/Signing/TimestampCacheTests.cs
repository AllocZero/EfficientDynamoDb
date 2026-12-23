using System;
using System.Globalization;
using System.Threading.Tasks;
using EfficientDynamoDb.Internal.Signing.Utils;
using NUnit.Framework;
using Shouldly;

namespace EfficientDynamoDb.Tests.Internal.Signing
{
    [TestFixture]
    public class TimestampCacheTests
    {
        private static readonly DateTime LastSecondOfDay = new DateTime(2026, 12, 21, 23, 59, 59, DateTimeKind.Utc);

        [Test]
        public void GetOrFormat_ShouldReuseTextOnlyWithinSameSecond()
        {
            var cache = new TimestampCache();

            var first = cache.GetOrFormat(LastSecondOfDay);

            first.ShouldBe("20261221T235959Z");
            cache.GetOrFormat(LastSecondOfDay.AddTicks(TimeSpan.TicksPerSecond - 1)).ShouldBeSameAs(first);
            cache.GetOrFormat(LastSecondOfDay.AddSeconds(1)).ShouldBe("20261222T000000Z");
            // The clock can be adjusted backwards
            cache.GetOrFormat(LastSecondOfDay.AddTicks(-1)).ShouldBe("20261221T235958Z");
        }

        [Test]
        public void GetOrFormat_ConcurrentRequests_ShouldAlwaysMatchTimestamp()
        {
            var cache = new TimestampCache();

            Parallel.For(0, 200_000, i =>
            {
                var timestamp = LastSecondOfDay.AddSeconds(i % 3);
                cache.GetOrFormat(timestamp).ShouldBe(timestamp.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
            });
        }
    }
}
