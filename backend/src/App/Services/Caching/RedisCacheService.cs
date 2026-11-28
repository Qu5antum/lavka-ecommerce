using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

namespace App.Services.Caching;


public interface IRedisCacheService
{
    Task<T?> GetDataAsync<T>(string key, CancellationToken cancellationToken = default);

    Task SetDataAsync<T>(string key, T data, TimeSpan? expiration = null, CancellationToken cancellationToken = default);

    Task RemoveDataAsync(string key, CancellationToken cancellationToken = default);
    Task InvalidateByPatternAsync(string pattern, CancellationToken cancellationToken = default);
    Task InvalidateUserOrdersAsync(Guid userId, CancellationToken cancellationToken = default);
}


public class RedisCacheService : IRedisCacheService
{
    private readonly IDistributedCache _cache;
    private readonly IConnectionMultiplexer _redis;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public RedisCacheService(IDistributedCache cache, IConnectionMultiplexer redis)
    {
        _cache = cache;
        _redis = redis;
    }

    public async Task<T?> GetDataAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        var data = await _cache.GetStringAsync(key, cancellationToken);

        if (data is null)
            return default;

        return JsonSerializer.Deserialize<T>(data, JsonOptions);
    }

    public async Task SetDataAsync<T>(string key, T data, TimeSpan? expiration = null, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(data, JsonOptions);

        var options = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow =
                expiration ?? TimeSpan.FromMinutes(5)
        };

        await _cache.SetStringAsync(key, json, options, cancellationToken);
    }

    public async Task RemoveDataAsync(string key, CancellationToken cancellationToken = default)
    {
        await _cache.RemoveAsync(key, cancellationToken);
    }

    public async Task InvalidateByPatternAsync(string pattern, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

        var db = _redis.GetDatabase();
        var keys = new List<RedisKey>();

        foreach (var endpoint in _redis.GetEndPoints())
        {
            var server = _redis.GetServer(endpoint);

            if (server.IsReplica || !server.IsConnected)
                continue;

            await foreach (var key in server.KeysAsync(pattern: pattern))
            {
                cancellationToken.ThrowIfCancellationRequested();
                keys.Add(key);
            }
        }

        if (keys.Count > 0)
        {
            await db.KeyDeleteAsync(keys.ToArray());
        }
    }

    public Task InvalidateUserOrdersAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return InvalidateByPatternAsync($"*orders:{userId}:*", cancellationToken);
    }
}