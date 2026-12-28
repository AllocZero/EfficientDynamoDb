using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.JsonConverters;
using EfficientDynamoDb.Internal.Operations.Shared;
using EfficientDynamoDb.Internal.Signing;
using EfficientDynamoDb.Internal.Signing.Crypto;
using EfficientDynamoDb.Internal.Signing.Utils;
using Microsoft.IO;

namespace EfficientDynamoDb.Internal
{
    internal class HttpApi
    {
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            Converters = { new DdbEnumJsonConverterFactory(), new UnixDateTimeJsonConverter() }
        };
        
        private readonly DynamoDbContextConfig _config;
        private readonly string _serviceName;
        private readonly Uri _requestUri;
        private readonly SigningKeyCache _signingKeyCache = new();
        private readonly TimestampCache _timestampCache = new();

        public HttpApi(DynamoDbContextConfig config, string serviceName)
        {
            _config = config;
            _serviceName = serviceName;
            // Request URI can be relative when HttpClient has a base address
            _requestUri = new Uri(config.RegionEndpoint.BuildRequestUri(serviceName), UriKind.RelativeOrAbsolute);
        }

        public async ValueTask<HttpResponseMessage> SendAsync(HttpContent httpContent, CancellationToken cancellationToken = default)
        {
            var (response, exception) = await SendSafeAsync(httpContent, cancellationToken).ConfigureAwait(false);
            if (exception != null)
                throw exception;

            return response!;
        }

        public async ValueTask<(HttpResponseMessage? Response, DdbException? Exception)> SendSafeAsync(HttpContent httpContent,
            CancellationToken cancellationToken = default)
        {
            try
            {
                int internalServerErrorRetries = 0,
                    limitExceededRetries = 0,
                    provisionedThroughputExceededRetries = 0,
                    requestLimitExceededRetries = 0,
                    serviceUnavailableRetries = 0,
                    throttlingRetries = 0,
                    ioRetries = 0;
                
                while (true)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, _requestUri);
                    request.Content = httpContent;
                    // Validation is redundant for a constant value
                    request.Headers.TryAddWithoutValidation(HeaderKeys.AcceptEncodingHeader, "gzip");

                    try
                    {
                        var httpClient = _config.HttpClientFactory.CreateHttpClient();
                        var credentials = await _config.CredentialsProvider.GetCredentialsAsync(cancellationToken).ConfigureAwait(false);
                        var metadata = new SigningMetadata(_config.RegionEndpoint, credentials, _timestampCache.GetOrFormat(DateTime.UtcNow),
                            httpClient.DefaultRequestHeaders, httpClient.BaseAddress, _serviceName);

                        if (httpContent is DynamoDbHttpContent ddbContent && GlobalDynamoDbConfig.UseMemoryStreamPooling)
                        {
                            var contentMemory = await ddbContent.GetSerializedContentAsync().ConfigureAwait(false);
                            AwsRequestSigner.Sign(request, contentMemory.Span, in metadata, _signingKeyCache);
                        }
                        else
                        {
                            var stream = await httpContent.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                            AwsRequestSigner.Sign(request, (RecyclableMemoryStream) stream, in metadata, _signingKeyCache);
                        }

                        var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

                        if (response.IsSuccessStatusCode)
                            return (response, null);
                        
                        var error = await ErrorHandler.ProcessErrorAsync(_config.Metadata, response, cancellationToken).ConfigureAwait(false);
                        
                        switch (error)
                        {
                            case ProvisionedThroughputExceededException when _config.RetryStrategies.ProvisionedThroughputExceededStrategy.TryGetRetryDelay(provisionedThroughputExceededRetries++, out var delay):
                            case LimitExceededException when _config.RetryStrategies.LimitExceededStrategy.TryGetRetryDelay(limitExceededRetries++, out delay):
                            case InternalServerErrorException when _config.RetryStrategies.InternalServerErrorStrategy.TryGetRetryDelay(internalServerErrorRetries++, out delay):
                            case RequestLimitExceededException when _config.RetryStrategies.RequestLimitExceededStrategy.TryGetRetryDelay(requestLimitExceededRetries++, out delay):
                            case ServiceUnavailableException when _config.RetryStrategies.ServiceUnavailableStrategy.TryGetRetryDelay(serviceUnavailableRetries++, out delay):
                            case ThrottlingException when _config.RetryStrategies.ThrottlingStrategy.TryGetRetryDelay(throttlingRetries++, out delay):
                                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                                break;
                            case not null:
                                return (null, error);
                        }
                    }
                    catch (HttpRequestException ex) when (ex.InnerException is IOException or SocketException)
                    {
                        if (_config.RetryStrategies.IoExceptionStrategy.TryGetRetryDelay(ioRetries++, out var delay))
                        {
                            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                        }
                        else
                        {
                            // Exception is not caused by DDB but by network issues so we're not returning DdbException here.
                            throw;
                        }
                    }
                    finally
                    {
                        request.Content = null;
                    }
                }
            }
            finally
            {
                httpContent.Dispose();
            }
        }

        public async ValueTask<TResponse> SendAsync<TResponse>(HttpContent httpContent, CancellationToken cancellationToken = default)
        {
            using var response = await SendAsync(httpContent, cancellationToken).ConfigureAwait(false);

            await using var responseStream = await response.GetDecodedStreamAsync().ConfigureAwait(false);
            return (await JsonSerializer.DeserializeAsync<TResponse>(responseStream, _jsonOptions, cancellationToken).ConfigureAwait(false))!;
        }
    }
}
