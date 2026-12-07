namespace StudentFeeLedger.Api.Services;

public record CachedIdempotencyResult(int StatusCode, string ResponseJson);

public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);

    Task<bool> TryAcquireInFlightAsync(string key, TimeSpan ttl);
    Task ReleaseInFlightAsync(string key);
    Task<CachedIdempotencyResult?> GetIdempotencyResultAsync(string key);
    Task SetIdempotencyResultAsync(string key, CachedIdempotencyResult result, TimeSpan ttl);
}
