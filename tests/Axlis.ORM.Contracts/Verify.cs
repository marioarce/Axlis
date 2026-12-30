namespace Axlis.ORM.Contracts;

/// <summary>Ends a check that found a difference.</summary>
internal sealed class ContractFailedException(string message) : Exception(message);

/// <summary>Ends a check that cannot run.</summary>
internal sealed class ContractSkippedException(string message) : Exception(message);

/// <summary>What the checks use to compare.</summary>
internal static class Verify
{
    public static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new ContractFailedException(message);
        }
    }

    public static T NotNull<T>(T? value, string what) where T : class
        => value ?? throw new ContractFailedException($"{what} is missing.");

    public static void HasText(string? value, string what)
        => True(!string.IsNullOrWhiteSpace(value), $"{what} is empty.");

    public static void Equal<T>(T expected, T actual, string what)
        => True(EqualityComparer<T>.Default.Equals(expected, actual), $"{what} is '{actual}', but should be '{expected}'.");

    public static void IsId(string? value, string what)
        => True(Guid.TryParse(value, out _), $"{what} is '{value}', which is not an ID.");

    /// <summary>Compares IDs by value, because a stored list of IDs can have another format than an item.</summary>
    public static void SameId(string? expected, string? actual, string what)
        => True(
            Guid.TryParse(expected, out var first) && Guid.TryParse(actual, out var second) && first == second,
            $"{what} is '{actual}', but should be '{expected}'.");

    public static void SameIds(IEnumerable<string?> expected, IEnumerable<string?> actual, string what)
        => Equal(string.Join(", ", expected.Select(ToKey)), string.Join(", ", actual.Select(ToKey)), what);

    /// <summary>Ends the check if a setting is empty.</summary>
    public static string Setting(string? value, string name)
        => string.IsNullOrWhiteSpace(value) ? throw new ContractSkippedException($"Needs the setting '{name}'.") : value!;

    public static string ToKey(string? id) => Guid.TryParse(id, out var guid) ? guid.ToString("D") : id ?? "null";
}
