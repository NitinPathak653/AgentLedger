using System.Net;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AgentLedger.Agent;

/// <summary>The connection to our MCP server. The agent has no other way to AgentLedger.</summary>
public static class LedgerTools
{
    public static async Task<McpClient> ConnectAsync(Uri server, string? key)
    {
        try
        {
            return await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
            {
                Endpoint = server,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {key}" },
            }));
        }
        catch (HttpRequestException ex)
        {
            throw new IOException(ex.StatusCode == HttpStatusCode.Unauthorized
                ? "The MCP server does not know this key. Is AGENTLEDGER_KEY set in this terminal?"
                : $"Cannot reach the MCP server at {server}. Is it running?", ex);
        }
    }

    /// <summary>The invoices that still need work. Plain code calls the tool here, no model.</summary>
    public static async Task<List<string>> OpenInvoicesAsync(McpClient mcp)
    {
        var numbers = new List<string>();
        foreach (var status in new[] { "Received", "Matched" })
        {
            var result = await mcp.CallToolAsync("search_invoices", new Dictionary<string, object?> { ["status"] = status });
            var text = result.Content.OfType<TextContentBlock>().First().Text;
            if (result.IsError == true) throw new IOException(text);
            numbers.AddRange(JsonSerializer.Deserialize<Found>(text, JsonSerializerOptions.Web)!.Invoices.Select(i => i.InvoiceNumber));
        }
        return numbers;
    }

    private sealed record Found(List<FoundInvoice> Invoices);
    private sealed record FoundInvoice(string InvoiceNumber);
}