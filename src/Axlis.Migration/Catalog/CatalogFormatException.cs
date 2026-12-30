namespace Axlis.Migration.Catalog;

/// <summary>The content of a template catalog is not valid.</summary>
public sealed class CatalogFormatException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What is wrong, and where.</param>
    /// <param name="innerException">The error that caused it, if any.</param>
    public CatalogFormatException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
