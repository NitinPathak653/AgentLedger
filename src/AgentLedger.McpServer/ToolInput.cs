using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AgentLedger.McpServer;

/// <summary>What a model sends is untrusted input, like a web form. A good message lets it correct itself.</summary>
public static class ToolInput
{
    public static Guid Id(string value, string name, string whereToFindIt) =>
        Guid.TryParse(value, out var id)
            ? id
            : throw new McpException($"'{value}' is not a valid {name}. {whereToFindIt}");

    /// <summary>Runs around every tool call. Without it, a missing or wrong argument only gives "An error occurred".</summary>
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> ExplainBadArguments(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, ct) =>
        {
            try
            {
                return await next(request, ct);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                throw new McpException("An argument is missing or has a value that is not allowed. " +
                    "Compare them with the input schema of this tool, and leave out optional arguments that you do not need.", ex);
            }
        };
}