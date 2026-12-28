using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AgentLedger.Playground;

/// <summary>Step 12: talks to our MCP server the way any AI application does.</summary>
public class McpExperiments(IChatClient chat)
{
    private static readonly Uri Server = new(Environment.GetEnvironmentVariable("AGENTLEDGER_MCP") ?? "http://localhost:5100/mcp");
    private static readonly string? Key = Environment.GetEnvironmentVariable("AGENTLEDGER_KEY");
    
    private static async Task<McpClient> ConnectAsync()
    {
        try
        {
            return await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
            {
                Endpoint = Server,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {Key}" },
            }));
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new IOException("The MCP server does not know this key. Is AGENTLEDGER_KEY set in this terminal?", ex);
        }
        catch (HttpRequestException ex) // otherwise Program.cs would blame Ollama
        {
            throw new IOException($"Cannot reach the MCP server at {Server}. Is it running?", ex);
        }
    }

    /// <summary>What a client learns when it connects: this is all that a model will ever know about our code.</summary>
    public static async Task ListAsync()
    {
        await using var mcp = await ConnectAsync();
        Console.WriteLine($"{mcp.ServerInfo?.Name} {mcp.ServerInfo?.Version}, protocol {mcp.NegotiatedProtocolVersion}\n{mcp.ServerInstructions}\n");
        foreach (var tool in await mcp.ListToolsAsync())
            Console.WriteLine($"{tool.Name}({string.Join(", ", Parameters(tool))}){(tool.ProtocolTool.Annotations?.ReadOnlyHint == true ? "  [only reads]" : "")}\n  {tool.Description}\n");
    }

    /// <summary>Calls one tool by hand, without any model: call search_invoices vendor=acme status=Matched</summary>
    public static async Task CallAsync(string tool, IEnumerable<string> pairs)
    {
        var arguments = pairs.Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => (object?)p.ElementAtOrDefault(1));
        await using var mcp = await ConnectAsync();

        CallToolResult result;
        try
        {
            result = await mcp.CallToolAsync(tool, arguments);
        }
        catch (McpProtocolException ex) // the server refused the request itself, so no tool ran
        {
            Console.WriteLine(ex.Message);
            return;
        }

        if (result.IsError == true) Console.WriteLine("The tool says that something went wrong:");
        foreach (var text in result.Content.OfType<TextContentBlock>()) Console.WriteLine(Pretty(text.Text));
    }

    /// <summary>Shows a model our tools and prints which one it WANTS to call. Nobody runs it.</summary>
    public async Task PickAsync(string question)
    {
        await using var mcp = await ConnectAsync();
        var answer = await chat.GetResponseAsync(
            [new(ChatRole.System, mcp.ServerInstructions), new(ChatRole.User, question)],
            new ChatOptions { Temperature = 0, MaxOutputTokens = 300, Tools = [.. await mcp.ListToolsAsync()] });

        var calls = answer.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        foreach (var call in calls) Console.WriteLine($"The model wants to call: {call.Name}({JsonSerializer.Serialize(call.Arguments)})");
        if (calls.Count == 0) Console.WriteLine($"No tool. The model says: {answer.Text}");
        Console.WriteLine($"[{answer.Usage?.InputTokenCount} tokens in, {answer.Usage?.OutputTokenCount} out]");
    }

    private static IEnumerable<string> Parameters(McpClientTool tool)
    {
        var required = tool.JsonSchema.TryGetProperty("required", out var names) ? names.EnumerateArray().Select(n => n.GetString()).ToList() : [];
        return tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => required.Contains(p.Name) ? p.Name : p.Name + "?");
    }

    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Pretty(string text)
    {
        try
        {
            return JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(text), Readable);
        }
        catch (JsonException) // an error message is plain text
        {
            return text;
        }
    }
}