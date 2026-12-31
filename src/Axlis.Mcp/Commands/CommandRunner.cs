using ModelContextProtocol.Protocol;

namespace Axlis.Mcp.Commands;

/// <summary>A command line that runs in this process.</summary>
internal delegate int Command(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken);

/// <summary>Runs a command line as a tool, one call at a time, because two commands can write the same file.</summary>
internal sealed class CommandRunner(Command command) : IDisposable
{
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>
    /// Runs a command. Text on the error output means that it failed. The exit code does not, because a command can
    /// use it to report what it found.
    /// </summary>
    public async Task<CallToolResult> RunAsync(string[] args, int startLine, bool canContinue, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // On another thread, so that the server can read the message that stops the command.
            return await Task.Run(
                () =>
                {
                    using var output = new StringWriter();
                    using var error = new StringWriter();
                    command(args, output, error, cancellationToken);
                    var failed = error.GetStringBuilder().Length > 0;
                    var text = failed ? error.ToString() + output : output.ToString();
                    return Result(OutputPart.Take(text.ReplaceLineEndings("\n"), startLine, canContinue), failed);
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    public static CallToolResult Result(string text, bool isError)
        => new() { Content = [new TextContentBlock { Text = text }], IsError = isError };

    public void Dispose() => _turn.Dispose();
}
