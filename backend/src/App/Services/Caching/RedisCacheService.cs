using System.Text.Json;
using App.Enum;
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
    Task InvalidateSellerOrdersAsync(Guid sellerUserId, CancellationToken cancellationToken = default);
    Task InvalidateOrdersWithStatusAsync(CancellationToken cancellationToken = default);
    Task InvalidatePaymentsWithStatusAsync(CancellationToken cancellationToken = default);
}

public class RedisCacheService : IRedisCacheService
{
    private readonly IDistributedCache _cache;
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RedisCacheService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public RedisCacheService(
        IDistributedCache cache,
        IConnectionMultiplexer redis,
        ILogger<RedisCacheService> logger)
    {
        _cache = cache;
        _redis = redis;
        _logger = logger;
    }

    public async Task<T?> GetDataAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        var data = await _cache.GetStringAsync(key, cancellationToken);

        if (data is null)
        {
            _logger.LogDebug("Cache miss for key {CacheKey}", key);
            return default;
        }

        _logger.LogDebug("Cache hit for key {CacheKey}", key);
        return JsonSerializer.Deserialize<T>(data, JsonOptions);
    }

    public async Task SetDataAsync<T>(
        string key,
        T data,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        var ttl = expiration ?? TimeSpan.FromMinutes(5);
        var json = JsonSerializer.Serialize(data, JsonOptions);

        var options = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl
        };

        await _cache.SetStringAsync(key, json, options, cancellationToken);
        _logger.LogDebug("Cached data for key {CacheKey} with TTL {Expiration}", key, ttl);
    }

    public async Task RemoveDataAsync(string key, CancellationToken cancellationToken = default)
    {
        await _cache.RemoveAsync(key, cancellationToken);
        _logger.LogInformation("Removed cache entry for key {CacheKey}", key);
    }

    public async Task InvalidateByPatternAsync(string pattern, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

        _logger.LogDebug("Starting cache invalidation by pattern {Pattern}", pattern);

        var db = _redis.GetDatabase();
        var keys = new List<RedisKey>();

        foreach (var endpoint in _redis.GetEndPoints())
        {
            var server = _redis.GetServer(endpoint);

            if (server.IsReplica || !server.IsConnected)
            {
                _logger.LogDebug(
                    "Skipping endpoint {EndPoint} (IsReplica: {IsReplica}, IsConnected: {IsConnected})",
                    endpoint,
                    server.IsReplica,
                    server.IsConnected);
                continue;
            }

            await foreach (var key in server.KeysAsync(pattern: pattern))
            {
                cancellationToken.ThrowIfCancellationRequested();
                keys.Add(key);
            }
        }

        if (keys.Count == 0)
        {
            _logger.LogDebug("No cache keys matched pattern {Pattern}", pattern);
            return;
        }

        var deletedCount = await db.KeyDeleteAsync(keys.ToArray());
        _logger.LogInformation(
            "Invalidated {DeletedCount} of {MatchedCount} cache keys matching pattern {Pattern}",
            deletedCount,
            keys.Count,
            pattern);
    }

    public Task InvalidateUserOrdersAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var pattern = $"*orders:{userId}:*";

        _logger.LogInformation("Invalidating orders cache for user {UserId} with pattern {Pattern}", userId, pattern);

        return InvalidateByPatternAsync(pattern, cancellationToken);
    }

    public Task InvalidateSellerOrdersAsync(Guid sellerUserId, CancellationToken cancellationToken = default)
    {
        var pattern = $"*orders:seller:{sellerUserId}:*";

        _logger.LogInformation("Invalidating orders cache for seller {sellerUserId} with pattern {Pattern}", sellerUserId, pattern);

        return InvalidateByPatternAsync(pattern, cancellationToken);
    }

    public Task InvalidateOrdersWithStatusAsync(CancellationToken cancellationToken = default)
    {
        var pattern = $"*orders:status:*";

        _logger.LogInformation("Invalidating orders cache for admin with pattern {Patter}", pattern);

        return InvalidateByPatternAsync(pattern, cancellationToken);
    }

    public Task InvalidatePaymentsWithStatusAsync(CancellationToken cancellationToken = default)
    {
        var pattern = $"*payments:status:*";

        _logger.LogInformation("Invalidating payments cache for admin with pattern {Pattern}", pattern);

        return InvalidateByPatternAsync(pattern, cancellationToken);
    }
}