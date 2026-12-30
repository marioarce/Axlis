namespace Axlis.Migration.Mapping;

/// <summary>A mapping file is not valid. The message names the entry.</summary>
public sealed class MappingFormatException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="innerException">The cause.</param>
    public MappingFormatException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
