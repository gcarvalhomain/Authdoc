using System.Collections.Concurrent;
using Authdoc.Storage;

namespace Authdoc.Tests;

// IFileStorage in memory, so the tests need no Azure account and no emulator.
public class InMemoryFileStorage : IFileStorage
{
    private readonly ConcurrentDictionary<string, (byte[] Content, string ContentType)> _files = new();

    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        _files[path] = (copy.ToArray(), contentType);
    }

    public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default)
    {
        Stream? stream = _files.TryGetValue(path, out var file) ? new MemoryStream(file.Content) : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        _files.TryRemove(path, out _);
        return Task.CompletedTask;
    }

    // For the asserts: the saved bytes, or null.
    public byte[]? Find(string path)
    {
        return _files.TryGetValue(path, out var file) ? file.Content : null;
    }
}
