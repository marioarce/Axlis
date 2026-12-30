using System.Collections.Concurrent;
using PowerCSharp.Feature.Cache.Abstractions;

namespace Axlis.ORM.Tests;

/// <summary>
/// Minimal cache for tests. Keys are case-sensitive on purpose, the strictest behavior a provider can have.
/// Only the members that <c>SitecoreItemCacheManager</c> uses are implemented.
/// </summary>
internal sealed class InMemoryCacheService : ICacheService
{
    private readonly ConcurrentDictionary<string, object?> _entries = new(StringComparer.Ordinal);

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        => Task.FromResult(_entries.TryGetValue(key, out var value) ? (T?)value : default);

    /// <summary>Runs before every write, so that a test can hold it.</summary>
    public Func<Task>? BeforeSet { get; set; }

    /// <summary>Gets every value just before other callers can read it.</summary>
    public Action<object?>? OnSet { get; set; }

    public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
    {
        if (BeforeSet != null)
        {
            await BeforeSet();
        }

        OnSet?.Invoke(value);
        _entries[key] = value;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        _entries.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public IReadOnlyCollection<string> GetKeys(CancellationToken cancellationToken = default)
        => _entries.Keys.ToArray();

    public bool TryGet<T>(string key, out T value, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public T? Get<T>(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public CacheResult<T> GetWithResult<T>(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<CacheResult<T>> GetWithResultAsync<T>(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public void Set<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public T GetOrCreate<T>(string key, Func<T> factory, TimeSpan? ttl = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public void Remove(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public void Clear(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task ClearAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyCollection<string>> GetKeysAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public CacheEntryMetadata? GetMetadata(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<CacheEntryMetadata?> GetMetadataAsync(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
