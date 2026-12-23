using System;
using System.Security.Cryptography;
using System.Text;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Signing.Constants;

namespace EfficientDynamoDb.Internal.Signing.Crypto
{
    /// <summary>
    /// Keeps the last derived SigV4 signing key. The key only depends on the secret key, date, region and service, so it's usually reused for the whole day.
    /// </summary>
    /// <remarks>
    /// Entries are immutable and replaced atomically, so a single instance can be shared by concurrent requests.
    /// In the worst case, concurrent requests derive the same key more than once.
    /// </remarks>
    internal sealed class SigningKeyCache
    {
        private volatile Entry? _entry;

        public ReadOnlySpan<byte> GetOrDerive(in SigningMetadata metadata)
        {
            var secretKey = metadata.Credentials.SecretKey;
            var region = metadata.RegionEndpoint.Region;
            var date = metadata.TimestampIso8601BasicDateString;

            // Compare by value because credentials providers are allowed to return a new credentials instance for every request.
            var entry = _entry;
            if (entry != null && entry.SecretKey == secretKey && entry.Region == region && date.SequenceEqual(entry.Date))
                return entry.Key;

            entry = new Entry(secretKey, region, date.ToString());
            _entry = entry;
            return entry.Key;
        }

        private sealed class Entry
        {
            public string SecretKey { get; }

            public string Region { get; }

            public string Date { get; }

            public byte[] Key { get; }

            public Entry(string secretKey, string region, string date)
            {
                SecretKey = secretKey;
                Region = region;
                Date = date;

                // To derive your signing key, use your secret access key to create a series of hash-
                // based message authentication codes (HMACs).
                //
                // Note that the date used in the hashing process is in the format YYYYMMDD (for
                // example, 20150830), and does not include the time.
                var secret = Encoding.UTF8.GetBytes("AWS4" + secretKey);
                var dateKey = HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(date));
                var regionKey = HMACSHA256.HashData(dateKey, Encoding.UTF8.GetBytes(region));
                var serviceKey = HMACSHA256.HashData(regionKey, Encoding.UTF8.GetBytes(ServiceNames.DynamoDb));
                Key = HMACSHA256.HashData(serviceKey, Encoding.UTF8.GetBytes(SigningConstants.AwsSignTerminator));
            }
        }
    }
}
