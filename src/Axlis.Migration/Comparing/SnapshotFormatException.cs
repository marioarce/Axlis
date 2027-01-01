namespace Axlis.Migration.Comparing;

/// <summary>The content of a snapshot is not valid.</summary>
public sealed class SnapshotFormatException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What is wrong, and where.</param>
    /// <param name="innerException">The error that caused it, if any.</param>
    public SnapshotFormatException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
