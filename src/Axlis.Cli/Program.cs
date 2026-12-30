using System.Text;
using Axlis.Cli;

// Paths and names can have letters outside the default code page of a Windows console.
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cancellation.Cancel();
};

return CommandLine.Run(args, Console.Out, Console.Error, cancellation.Token);
