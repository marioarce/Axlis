namespace Axlis.Cli;

/// <summary>The arguments after the name of a command.</summary>
internal sealed class Arguments
{
    private readonly Dictionary<string, string?> _options = new(StringComparer.Ordinal);

    /// <summary>The arguments that are not options.</summary>
    public List<string> Values { get; } = [];

    /// <summary>Splits the arguments into values and options.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="known">The options of the command. One that takes a value ends with <c>=</c>.</param>
    /// <exception cref="ArgumentsException">An option is unknown, repeated or has no value.</exception>
    public static Arguments Parse(ReadOnlySpan<string> args, params string[] known)
    {
        var result = new Arguments();
        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            if (!arg.StartsWith('-'))
            {
                result.Values.Add(arg);
                continue;
            }

            var hasValue = known.Contains(arg + "=");
            if (!hasValue && !known.Contains(arg))
            {
                throw new ArgumentsException($"Unknown option '{arg}'.");
            }

            if (hasValue && (++index == args.Length || string.IsNullOrWhiteSpace(args[index]) || args[index].StartsWith('-')))
            {
                throw new ArgumentsException($"The option '{arg}' needs a value.");
            }

            if (!result._options.TryAdd(arg, hasValue ? args[index] : null))
            {
                throw new ArgumentsException($"The option '{arg}' is there twice.");
            }
        }

        return result;
    }

    /// <summary>Whether an option is there.</summary>
    public bool Has(string option) => _options.ContainsKey(option);

    /// <summary>The value of an option, or <c>null</c> without the option.</summary>
    public string? Get(string option) => _options.GetValueOrDefault(option);
}

/// <summary>The arguments are not valid. The message is for the person who typed them.</summary>
internal sealed class ArgumentsException(string message) : Exception(message);
