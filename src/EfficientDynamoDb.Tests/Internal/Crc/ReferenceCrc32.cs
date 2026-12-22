using System;

namespace EfficientDynamoDb.Tests.Internal.Crc
{
    /// <summary>
    /// Bitwise reference implementation of CRC-32 (IEEE 802.3)
    /// </summary>
    internal static class ReferenceCrc32
    {
        public static uint Append(uint crc, ReadOnlySpan<byte> data)
        {
            crc = ~crc;
            foreach (var item in data)
            {
                crc ^= item;
                for (var i = 0; i < 8; i++)
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }

            return ~crc;
        }
    }
}
