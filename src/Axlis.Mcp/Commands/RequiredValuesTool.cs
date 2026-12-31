using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Axlis.Mcp.Commands;

/// <summary>Names the values that a call lacks. The SDK only says that the call failed.</summary>
internal sealed class RequiredValuesTool(McpServerTool tool) : DelegatingMcpServerTool(tool)
{
    public override ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
    {
        var missing = ProtocolTool.InputSchema.TryGetProperty("required", out var required)
            ? required.EnumerateArray()
                .Select(name => name.GetString()!)
                .Where(name => request.Params?.Arguments?.TryGetValue(name, out var value) != true || value.ValueKind == JsonValueKind.Null)
                .ToList()
            : [];
        return missing.Count == 0
            ? base.InvokeAsync(request, cancellationToken)
            : ValueTask.FromResult(CommandRunner.Result($"The call is refused. It needs a value for '{string.Join("', '", missing)}'.\n", isError: true));
    }
}
