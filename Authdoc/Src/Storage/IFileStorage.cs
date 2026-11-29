namespace Authdoc.Storage;

// Where the bytes of document files live. The app uses Azure Blob Storage (BlobFileStorage);
// the tests use a version in memory, like the InMemory database.
// A path is always "{ownerId}/{documentId}", never a name typed by the user.
public interface IFileStorage
{
    // Saves the content at the path. A file already at the path is replaced.
    Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default);

    // Opens the file to read, or returns null when there is no file at the path.
    Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default);

    // Deletes the file. A missing file is not an error.
    Task DeleteAsync(string path, CancellationToken cancellationToken = default);
}
