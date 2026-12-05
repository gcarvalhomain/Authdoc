namespace Authdoc.Models;

// The orders of the documents list (GET /api/documents?sort=...).
public enum DocumentSort
{
    Created, // Oldest first.
    Newest, // Newest first.
    Name, // A to Z.
    Expiry // Earliest expiry date first, documents without one last.
}
