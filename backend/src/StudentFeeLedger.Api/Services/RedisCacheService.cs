using System.Text.Json;
using StackExchange.Redis;

namespace StudentFeeLedger.Api.Services;

public sealed class RedisCacheService : ICacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<RedisCacheService> _logger;

    public RedisCacheService(IConnectionMultiplexer? redis, ILogger<RedisCacheService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    private IDatabase? Db => _redis is { IsConnected: true } ? _redis.GetDatabase() : null;

    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        var db = Db;
        if (db is null) return default;

        try
        {
            var val = await db.StringGetAsync(key);
            if (!val.HasValue) return default;
            return JsonSerializer.Deserialize<T>(val!, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis GET failed for key {Key}", key);
            return default;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default)
    {
        var db = Db;
        if (db is null) return;

        try
        {
            var json = JsonSerializer.Serialize(value, JsonOptions);
            await db.StringSetAsync(key, json, ttl);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis SET failed for key {Key}", key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        var db = Db;
        if (db is null) return;

        try
        {
            await db.KeyDeleteAsync(key);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis DEL failed for key {Key}", key);
        }
    }

    public async Task<bool> TryAcquireInFlightAsync(string key, TimeSpan ttl)
    {
        var db = Db;
        if (db is null) return true; // Fall back cleanly to DB locking if Redis is unavailable

        try
        {
            return await db.StringSetAsync(key, "1", ttl, When.NotExists);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis in-flight lock failed for key {Key}", key);
            return true;
        }
    }

    public async Task ReleaseInFlightAsync(string key)
    {
        var db = Db;
        if (db is null) return;

        try
        {
            await db.KeyDeleteAsync(key);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis unlock failed for key {Key}", key);
        }
    }

    public async Task<CachedIdempotencyResult?> GetIdempotencyResultAsync(string key)
    {
        return await GetAsync<CachedIdempotencyResult>(key);
    }

    public async Task SetIdempotencyResultAsync(string key, CachedIdempotencyResult result, TimeSpan ttl)
    {
        await SetAsync(key, result, ttl);
    }
}
