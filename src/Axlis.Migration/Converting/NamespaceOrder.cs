namespace Axlis.Migration.Converting;

/// <summary>The usual ways to sort <c>using</c> lines.</summary>
internal sealed class NamespaceOrder(bool systemFirst) : IComparer<string>
{
    /// <summary><c>System</c> comes first, and then the alphabet.</summary>
    public static NamespaceOrder SystemFirst { get; } = new(true);

    private static NamespaceOrder Alphabet { get; } = new(false);

    /// <summary>Finds the way in which names are sorted, or <c>null</c> when they are not.</summary>
    public static NamespaceOrder? Find(IReadOnlyList<string> names)
        => new[] { SystemFirst, Alphabet }.FirstOrDefault(order => names.Zip(names.Skip(1)).All(pair => order.Compare(pair.First, pair.Second) <= 0));

    /// <inheritdoc/>
    public int Compare(string? x, string? y)
    {
        var bySystem = systemFirst ? IsSystem(y).CompareTo(IsSystem(x)) : 0;
        return bySystem != 0 ? bySystem : string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSystem(string? name) => name == "System" || name?.StartsWith("System.", StringComparison.Ordinal) == true;
}
