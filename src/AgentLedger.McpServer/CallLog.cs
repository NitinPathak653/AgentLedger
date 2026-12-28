using System.Diagnostics;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AgentLedger.McpServer;

/// <summary>One line for every tool call: which agent, which tool, how it ended. Reading leaves no trace in the audit log, but it does here.</summary>
public static class CallLog
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> WriteOneLine(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, ct) =>
        {
            var logger = request.Services!.GetRequiredService<ILoggerFactory>().CreateLogger("AgentLedger.McpServer.Calls");
            var clock = Stopwatch.StartNew();
            var outcome = "refused or failed"; // stays like this if an exception passes through
            try
            {
                var result = await next(request, ct);
                outcome = result.IsError == true ? "error" : "ok";
                return result;
            }
            finally
            {
                logger.LogInformation("{Agent} called {Tool}: {Outcome} in {Milliseconds} ms",
                    request.User?.Identity?.Name, request.Params?.Name, outcome, clock.ElapsedMilliseconds);
            }
        };
}