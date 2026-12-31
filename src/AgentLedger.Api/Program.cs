using AgentLedger.Api.Audit;
using AgentLedger.Api.Data;
using AgentLedger.Api.Ledger;
using AgentLedger.Api.Payments;
using AgentLedger.Api.Policy;
using AgentLedger.Api.Purchasing;
using AgentLedger.Api.Vendors;
using AgentLedger.Core.Policy;
using AgentLedger.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using AgentLedger.AI;
using AgentLedger.AI.Extraction;
using AgentLedger.Api.Invoices;
using AgentLedger.AI.Matching;
using AgentLedger.AI.Contracts;
using AgentLedger.Api.Contracts;
using AgentLedger.Api.Approvals;
using AgentLedger.Api.Security;

var builder = WebApplication.CreateBuilder(args);

builder.AddTelemetry();   // traces, metrics and logs, if somebody listens
builder.AddAccessRules(); // who may call which endpoint
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails(); // every error has the same JSON shape
builder.Services.AddValidation();     // checks [Required], [StringLength], ... before the endpoint runs

builder.Services.AddDbContext<AgentLedgerDbContext>(options => options
    .UseNpgsql(new NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("AgentLedger"))
    {
        MaxPoolSize = 20, // the default is 100, and that is more than a small Postgres can give us
    }.ConnectionString, npgsql => npgsql.UseVector())
    .UseSeeding((db, _) => SeedData.Seed(db))
    .UseAsyncSeeding((db, _, cancellationToken) => SeedData.SeedAsync(db, cancellationToken)));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(PolicyEngine.CreateDefault());
builder.Services.AddScoped<LedgerService>();
builder.Services.AddScoped<PaymentPolicyService>();
builder.Services.AddScoped<PaymentProposalService>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddSingleton(AiSettings.FromEnvironment());
builder.Services.AddSingleton(services => ChatClientFactory.Create(services.GetRequiredService<AiSettings>()));
builder.Services.AddScoped<InvoiceExtractor>();
builder.Services.AddScoped<InvoiceUploadService>();
builder.Services.AddScoped<MismatchExplainer>();
builder.Services.AddScoped<InvoiceMatchService>();
builder.Services.AddSingleton(services => ChatClientFactory.CreateEmbeddingGenerator(services.GetRequiredService<AiSettings>()));
builder.Services.AddScoped<TextEmbedder>();
builder.Services.AddScoped<ContractIngestionService>();
builder.Services.AddScoped<ContractSearch>();
builder.Services.AddScoped<ContractAssistant>();
builder.Services.AddScoped<PaymentTermsReader>();
builder.Services.AddScoped<PaymentPlanService>();

var app = builder.Build();

if (args.Contains("migrate")) // only bring the database up to date, then end. Aspire does this before it starts the API.
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AgentLedgerDbContext>().Database.MigrateAsync();
    if (args.Contains("demo")) await DemoData.AddAsync(scope.ServiceProvider); // something to look at
    return;
}

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // A malformed request is the caller's mistake (400), not ours (500).
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();
app.UseAuthentication(); // who is it?
app.UseAuthorization();  // may they do this?

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();;
}

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "AgentLedger.Api" })).WithTags("Health").AllowAnonymous();

app.MapVendorEndpoints();
app.MapPurchaseOrderEndpoints();
app.MapInvoiceEndpoints();
app.MapInvoiceSearchEndpoints();
app.MapContractEndpoints();
app.MapContractAnswerEndpoints();
app.MapLedgerEndpoints();
app.MapPolicyEndpoints();
app.MapPaymentProposalEndpoints();
app.MapApprovalEndpoints();
app.MapAuditEndpoints();

app.Run();