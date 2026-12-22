using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Soenneker.Dtos.HttpClientOptions;
using Soenneker.Extensions.Configuration;
using Soenneker.Pinecone.HttpClients.Abstract;
using Soenneker.Utils.HttpClientCache.Abstract;

namespace Soenneker.Pinecone.HttpClients;

/// <inheritdoc cref="IPineconeOpenApiHttpClient" />
public sealed class PineconeOpenApiHttpClient : IPineconeOpenApiHttpClient
{
    private readonly IHttpClientCache _httpClientCache;
    private readonly IConfiguration _config;
    private string? _cacheKey;

    public PineconeOpenApiHttpClient(IHttpClientCache httpClientCache, IConfiguration config)
    {
        _httpClientCache = httpClientCache;
        _config = config;
    }

    public ValueTask<HttpClient> Get(CancellationToken cancellationToken = default)
    {
        return _httpClientCache.Get(Volatile.Read(ref _cacheKey) ?? InitializeCacheKey(), (config: _config, baseUrl: _config.GetStringStrict("Pinecone:ClientBaseUrl")),
            static state =>
            {
                var apiKey = state.config.GetStringStrict("Pinecone:ApiKey");
                string authHeaderName = state.config["Pinecone:AuthHeaderName"] ?? "X-Pinecone-Api-Key";
                string? template = state.config["Pinecone:AuthHeaderValueTemplate"];
                string authHeaderValue = template is null ? apiKey : template.Replace("{token}", apiKey, StringComparison.Ordinal);

                return new HttpClientOptions
                {
                    BaseAddress = new Uri(state.baseUrl),
                    DefaultRequestHeaders = new Dictionary<string, string>
                    {
                        { authHeaderName, authHeaderValue },
                    }
                };
            }, cancellationToken);
    }

    private string InitializeCacheKey()
    {
        Span<byte> bytes = stackalloc byte[16];
        Guid.NewGuid().TryWriteBytes(bytes);
        string key = System.Buffers.Text.Base64Url.EncodeToString(bytes);
        return Interlocked.CompareExchange(ref _cacheKey, key, null) ?? key;
    }

    public void Dispose()
    {
        if (Volatile.Read(ref _cacheKey) is { } key)
            _httpClientCache.RemoveSync(key);
    }

    public ValueTask DisposeAsync()
    {
        return Volatile.Read(ref _cacheKey) is { } key ? _httpClientCache.Remove(key) : default;
    }
}
