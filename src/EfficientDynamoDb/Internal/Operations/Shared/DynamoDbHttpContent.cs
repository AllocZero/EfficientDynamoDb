using System;
using System.Buffers;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.Internal.Core;
using Microsoft.IO;

namespace EfficientDynamoDb.Internal.Operations.Shared
{
    internal abstract class DynamoDbHttpContent : HttpContent
    {
        internal static readonly RecyclableMemoryStreamManager MemoryStreamManager = new RecyclableMemoryStreamManager();
        private static readonly JsonWriterOptions JsonWriterOptions = new JsonWriterOptions {SkipValidation = true};

        private sealed class PooledWriter
        {
            public readonly PooledByteBufferWriter BufferWriter;
            public readonly Utf8JsonWriter JsonWriter;

            public PooledWriter()
            {
                BufferWriter = new PooledByteBufferWriter(rentImmediately: false);
                JsonWriter = new Utf8JsonWriter(BufferWriter, JsonWriterOptions);
            }
        }

        private static readonly PooledWriter?[] WriterPool = new PooledWriter?[Math.Min(Environment.ProcessorCount * 2, 32)];

        private MemoryStream? _pooledContentStream;
        private byte[]? _serializedBuffer;
        private int _serializedLength;

        protected DynamoDbHttpContent(string amzTarget)
        {
            Headers.TryAddWithoutValidation("X-AMZ-Target", amzTarget);
            Headers.TryAddWithoutValidation("Content-Type", "application/x-amz-json-1.0");
        }

        private static PooledWriter RentWriter(Stream? stream)
        {
            var pool = WriterPool;
            for (var i = 0; i < pool.Length; i++)
            {
                var item = pool[i];
                if (item != null && Interlocked.CompareExchange(ref pool[i], null, item) == item)
                {
                    item.BufferWriter.Bind(stream);
                    item.JsonWriter.Reset(item.BufferWriter);
                    return item;
                }
            }

            var created = new PooledWriter();
            created.BufferWriter.Bind(stream);
            return created;
        }

        private static void ReturnWriter(PooledWriter pooled)
        {
            pooled.BufferWriter.Unbind();

            var pool = WriterPool;
            for (var i = 0; i < pool.Length; i++)
            {
                if (pool[i] == null && Interlocked.CompareExchange(ref pool[i], pooled, null) == null)
                    return;
            }
        }

        internal ValueTask<ReadOnlyMemory<byte>> GetSerializedContentAsync()
        {
            if (_serializedBuffer != null)
                return new ValueTask<ReadOnlyMemory<byte>>(new ReadOnlyMemory<byte>(_serializedBuffer, 0, _serializedLength));

            var pooled = RentWriter(stream: null);
            var ddbWriter = new DdbWriter(pooled.JsonWriter, pooled.BufferWriter);
            ValueTask writeTask;
            try
            {
                writeTask = WriteDataAsync(ddbWriter);
            }
            catch
            {
                ReturnWriter(pooled);
                throw;
            }

            if (writeTask.IsCompletedSuccessfully)
            {
                try
                {
                    if (pooled.JsonWriter.BytesPending > 0)
                        pooled.JsonWriter.Flush();

                    (_serializedBuffer, _serializedLength) = pooled.BufferWriter.DetachBuffer();
                    return new ValueTask<ReadOnlyMemory<byte>>(new ReadOnlyMemory<byte>(_serializedBuffer, 0, _serializedLength));
                }
                finally
                {
                    ReturnWriter(pooled);
                }
            }

            return FinishGetSerializedContentAsync(pooled, writeTask);
        }

        private async ValueTask<ReadOnlyMemory<byte>> FinishGetSerializedContentAsync(PooledWriter pooled, ValueTask writeTask)
        {
            try
            {
                await writeTask.ConfigureAwait(false);
                if (pooled.JsonWriter.BytesPending > 0)
                    pooled.JsonWriter.Flush();

                (_serializedBuffer, _serializedLength) = pooled.BufferWriter.DetachBuffer();
                return new ReadOnlyMemory<byte>(_serializedBuffer, 0, _serializedLength);
            }
            finally
            {
                ReturnWriter(pooled);
            }
        }

        internal ValueTask<RecyclableMemoryStream> GetPooledContentStreamAsync()
        {
            if (_pooledContentStream is RecyclableMemoryStream existing)
                return new ValueTask<RecyclableMemoryStream>(existing);

            var stream = (RecyclableMemoryStream) MemoryStreamManager.GetStream();
            _pooledContentStream = stream;

            var pooled = RentWriter(stream);
            var ddbWriter = new DdbWriter(pooled.JsonWriter, pooled.BufferWriter);
            ValueTask writeTask;
            try
            {
                writeTask = WriteDataAsync(ddbWriter);
            }
            catch
            {
                ReturnWriter(pooled);
                throw;
            }

            if (writeTask.IsCompletedSuccessfully)
            {
                try
                {
                    pooled.BufferWriter.FlushSync(pooled.JsonWriter);
                    stream.Position = 0;
                    return new ValueTask<RecyclableMemoryStream>(stream);
                }
                finally
                {
                    ReturnWriter(pooled);
                }
            }

            return FinishGetPooledContentStreamAsync(stream, pooled, writeTask);
        }

        private static async ValueTask<RecyclableMemoryStream> FinishGetPooledContentStreamAsync(RecyclableMemoryStream stream, PooledWriter pooled, ValueTask writeTask)
        {
            try
            {
                await writeTask.ConfigureAwait(false);
                await pooled.BufferWriter.FlushAsync(pooled.JsonWriter).ConfigureAwait(false);
                stream.Position = 0;
                return stream;
            }
            finally
            {
                ReturnWriter(pooled);
            }
        }

        protected override Task<Stream> CreateContentReadStreamAsync()
        {
            if (_serializedBuffer != null)
                return Task.FromResult<Stream>(new MemoryStream(_serializedBuffer, 0, _serializedLength, writable: false, publiclyVisible: true));

            if (!GlobalDynamoDbConfig.UseMemoryStreamPooling)
                return base.CreateContentReadStreamAsync();

            var vt = GetPooledContentStreamAsync();
            if (vt.IsCompletedSuccessfully)
                return Task.FromResult<Stream>(vt.Result);

            return AwaitStreamAsync(vt);

            static async Task<Stream> AwaitStreamAsync(ValueTask<RecyclableMemoryStream> task) => await task.ConfigureAwait(false);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                _pooledContentStream?.Dispose();
                _pooledContentStream = null;

                var buffer = _serializedBuffer;
                if (buffer != null)
                {
                    _serializedBuffer = null;
                    buffer.AsSpan(0, _serializedLength).Clear();
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            if (_serializedBuffer != null)
                return stream.WriteAsync(new ReadOnlyMemory<byte>(_serializedBuffer, 0, _serializedLength)).AsTask();

            return SerializeToStreamSlowAsync(stream);
        }

        private async Task SerializeToStreamSlowAsync(Stream stream)
        {
            if (_pooledContentStream?.Length > 0)
            {
                await _pooledContentStream.CopyToAsync(stream).ConfigureAwait(false);
                _pooledContentStream.Position = 0;
                return;
            }

            var pooled = RentWriter(stream);
            try
            {
                var ddbWriter = new DdbWriter(pooled.JsonWriter, pooled.BufferWriter);
                await WriteDataAsync(ddbWriter).ConfigureAwait(false);
                await ddbWriter.FlushAsync().ConfigureAwait(false);
            }
            finally
            {
                ReturnWriter(pooled);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            if (_serializedBuffer != null)
            {
                length = _serializedLength;
                return true;
            }

            if (_pooledContentStream != null)
            {
                length = _pooledContentStream.Length;
                return true;
            }

            length = 0;
            return false;
        }

        /// <summary>
        /// When implementation suspects that amount of bytes written is close to 16KB, it should call <see cref="PooledByteBufferWriter.ShouldWrite"/> and in case of true result - call <see cref="PooledByteBufferWriter.WriteToStreamAsync"/>. <br/><br/>
        /// Keep in mind that <see cref="ValueTask"/> calls have a certain overhead, so we only want keep asynchronous writes for request content builders. <br/>
        /// Write implementations of <see cref="IAttributeValue"/> continue to be synchronous and in general are not expected to produce JSON bigger than 16KB.
        /// </summary>
        protected abstract ValueTask WriteDataAsync(DdbWriter writer);
    }
}
