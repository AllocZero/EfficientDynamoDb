using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace EfficientDynamoDb.Internal.Signing.Crypto
{
    internal static class CryptoService
    {
        public static byte[] ComputeSha256Hash(Stream stream) => SHA256.HashData(stream);

        public static byte[] ComputeSha256Hash(byte[] data) => SHA256.HashData(data);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputeSha256Hash(in ReadOnlySpan<byte> data, Span<byte> destination, out int bytesWritten)
        {
            bytesWritten = SHA256.HashData(data, destination);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryComputeSha256Hash(in ReadOnlySpan<byte> data, Span<byte> destination, out int bytesWritten) =>
            SHA256.TryHashData(data, destination, out bytesWritten);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryHmacSignBinary(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data, Span<byte> destination, out int bytesWritten)
        {
            if (data.Length == 0)
                throw new ArgumentNullException(nameof(data), "Please specify data to sign.");

            return HMACSHA256.TryHashData(key, data, destination, out bytesWritten);
        }
    }
}
