using IHttpClientFactory = EfficientDynamoDb.Configs.Http.IHttpClientFactory;

namespace EfficientDynamoDb.IntegrationTests.DataPlane;

/// <summary>
/// Drops the connection while the body of the first request is being sent. All later requests go to the original backend.
/// </summary>
internal sealed class ConnectionDroppingHttpClientFactory(IHttpClientFactory innerFactory) : IHttpClientFactory
{
    private int _attemptsCount;

    public int AttemptsCount => _attemptsCount;

    // EfficientDynamoDb gets a client for every attempt, including retries
    public HttpClient CreateHttpClient() =>
        Interlocked.Increment(ref _attemptsCount) == 1 ? new HttpClient(new DroppedConnectionHandler()) : innerFactory.CreateHttpClient();

    private sealed class DroppedConnectionHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Throws the same HttpRequestException with an inner IOException as a real connection does
            await request.Content!.CopyToAsync(new DroppedConnectionStream(), cancellationToken);
            throw new InvalidOperationException("The request body is empty.");
        }
    }

    private sealed class DroppedConnectionStream : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("The connection was dropped.");
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
