using System.Collections.Concurrent;
using LiveContest.Core.Interfaces;

namespace LiveContest.Infrastructure.Services;

public class InMemoryImageStorageService : IImageStorageService
{
    private readonly ConcurrentDictionary<string, byte[]> _store = new();

    public Task EnsureBucketExistsAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task UploadAsync(Stream stream, string objectKey, string contentType, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        _store[objectKey] = ms.ToArray();
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        _store.TryRemove(objectKey, out _);
        return Task.CompletedTask;
    }

    public string GetPublicUrl(string objectKey) => $"/images/{objectKey}";

    // Helpers for tests
    public bool Exists(string objectKey) => _store.ContainsKey(objectKey);
    public IReadOnlyDictionary<string, byte[]> All => _store;
}
