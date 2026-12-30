var builder = DistributedApplication.CreateBuilder(args);

// The database of Step 3: the same image, name, port, password and volume as in compose.yaml, so all your data is still there.
var password = builder.AddParameter("postgres-password", "agentledger-dev", secret: true); // local development only
var postgres = builder.AddPostgres("postgres", password: password, port: 5432)
    .WithImage("pgvector/pgvector", "pg17")
    .WithContainerName("agentledger-postgres")
    .WithVolume("agentledger_agentledger-pgdata", "/var/lib/postgresql/data")
    .WithLifetime(ContainerLifetime.Persistent) // keeps running when Aspire stops: the tests need it too
    .WithEndpointProxySupport(false);
var database = postgres.AddDatabase("AgentLedger", databaseName: "agentledger"); // becomes ConnectionStrings:AgentLedger

// Ollama runs on your computer, with the models that you already have. Aspire does not start it, it only watches it.
var ollama = builder.AddExternalService("ollama", "http://localhost:11434/").WithHttpHealthCheck("/");

// Aspire tells every program to put whole prompts into the traces. Ours contain contracts and invoices, so we say no,
// except when you ask for it: aspire run -- --prompts true
var prompts = builder.Configuration["prompts"] ?? "false";
const string CapturePrompts = "OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT";

// The agent writes one file per run into this folder, and the page about costs adds them up.
var runs = Path.GetFullPath("../../runs", builder.AppHostDirectory);

// Brings the database up to date and ends. Only then may the API start.
var migrations = builder.AddDotnetProject("migrations", "../AgentLedger.Api/AgentLedger.Api.csproj",
        options => options.ExcludeLaunchProfile = true) // it answers no requests, so it must not take port 5121
    .WithArgs("migrate")
    .WithReference(database).WaitFor(database);

var api = builder.AddDotnetProject("api", "../AgentLedger.Api/AgentLedger.Api.csproj")
    .WithReference(database)
    .WithEnvironment(CapturePrompts, prompts)
    .WaitForCompletion(migrations)
    .WithHttpHealthCheck("/health");

var mcp = builder.AddDotnetProject("mcp", "../AgentLedger.McpServer/AgentLedger.McpServer.csproj")
    .WithEnvironment("LedgerApi__BaseUrl", api.GetEndpoint("http"))
    .WaitFor(api)
    .WithHttpHealthCheck("/health");

// The approval inbox. It gets no key: each person signs in with their own.
builder.AddDotnetProject("web", "../AgentLedger.Web/AgentLedger.Web.csproj")
    .WithEnvironment("LedgerApi__BaseUrl", api.GetEndpoint("http"))
    .WithEnvironment("AGENTLEDGER_RUNS", runs)
    .WaitFor(api)
    .WithHttpHealthCheck("/health");

// The agent does not run all day. You start it with a button in the dashboard.
builder.AddDotnetProject("agent", "../AgentLedger.Agent/AgentLedger.Agent.csproj")
    .WithArgs("all")
    .WithEnvironment("AGENTLEDGER_MCP", ReferenceExpression.Create($"{mcp.GetEndpoint("http")}/mcp"))
    .WithEnvironment("AGENTLEDGER_KEY", builder.AddParameter("agent-key", secret: true))
    .WithEnvironment("AGENTLEDGER_RUNS", runs)
    .WithEnvironment(CapturePrompts, prompts)
    .WaitFor(mcp).WaitFor(ollama)
    .WithExplicitStart();

builder.Build().Run();