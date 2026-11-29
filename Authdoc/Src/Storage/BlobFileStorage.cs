using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Authdoc.Storage;

// IFileStorage on Azure Blob Storage. In development the connection string
// "UseDevelopmentStorage=true" points to Azurite, the free local emulator.
// The container is private: files go out only through the API, after the owner check.
public sealed class BlobFileStorage : IFileStorage
{
    private readonly BlobContainerClient _container;
    private volatile bool _containerExists;

    public BlobFileStorage(string connectionString, string containerName)
    {
        // Only builds the client: nothing connects to Azure until the first call.
        _container = new BlobContainerClient(connectionString, containerName);
    }

    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        await EnsureContainerAsync(cancellationToken);

        // This overload replaces a file that is already at the path.
        await _container.GetBlobClient(path).UploadAsync(
            content,
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } },
            cancellationToken);
    }

    public async Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _container.GetBlobClient(path).OpenReadAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException exception) when (exception.Status == StatusCodes.Status404NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        await _container.GetBlobClient(path).DeleteIfExistsAsync(cancellationToken: cancellationToken);
    }

    // A new Azurite, or a new storage account, has no container yet. It is created
    // once, private (no public access), the first time a file is saved.
    private async Task EnsureContainerAsync(CancellationToken cancellationToken)
    {
        if (_containerExists)
        {
            return;
        }

        await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
        _containerExists = true;
    }
}
