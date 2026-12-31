# AgentLedger

AI accounts-payable system. The one rule: the AI proposes, the code decides.
An agent may read, compare and propose payments; only deterministic C# rules
(the policy engine) or a human can approve one.

## Architecture rules

- AgentLedger.Core holds the domain, ledger and policy engine. It must never
  reference any AI, LLM, HTTP or database package.
- Other projects depend on Core, never the other way round.
- Money is always `decimal`, never `double` or `float`.
- There is no tool or endpoint that lets an agent execute a payment.
- Every payment proposal goes through `PaymentProposalService`: one transaction,
  requester lock first, vendor lock second, then load.
- The ledger and the audit log are append-only (C# guard plus database triggers).
- All AI code lives in `AgentLedger.AI` and talks to models only through `IChatClient`.
  `ChatClientFactory` is the only class that knows the provider.
- LLM output is untrusted input: validate it in C#. Never let a model calculate,
  and never take a bank account from its answer.
- Every LLM call sets `Temperature` and `MaxOutputTokens`. Unit tests use a fake `IChatClient`.
- Invoices are read by `InvoiceExtractor`: the model copies text, `InvoiceValidator` checks it. `ExtractedInvoice` is untrusted; only `InvoiceValidator` creates an `InvoiceData`.
- Every extracted value must appear in the document. One retry, then a person. An uploaded invoice is `Received`, never `Matched`.
- Only `InvoiceMatchService` marks an invoice as matched. `ThreeWayMatcher` in Core decides; it counts what earlier invoices for the same order already billed. Lock the order first.
- `MismatchExplainer` only writes text for people. No code may read it, and match findings
  never repeat text from the invoice.
- Contracts are cut by `ContractChunker` (one clause = one chunk) and embedded only through
  `TextEmbedder`, which adds the right prefix. If the way of cutting changes, change `Recipe`.
- Every search in contract chunks filters by `VendorId`. The caller names the vendor;
  never take it from the document or from a model.
  - Contract answers are grounded: `ContractAssistant` and `PaymentTermsReader` accept nothing without
  a quote that `Grounding` finds in the clause. Our code names the source, never the model.
- `PaymentPlanner` in Core calculates dates and discounts. A clause with a number that we did not
  use goes to a person. A payment plan is advice and changes nothing.
- Fields of a structured answer are numbered (`step1_...`): Ollama sorts them by name, and the
  quote must come before the answer.
  - `AgentLedger.McpServer` is the only door for agents. It references no other project and has no
  database access: tools only call our API through `LedgerApi`.
- No tool approves or executes a payment. A new tool needs a change in `McpServerTests`.
- What a model must not decide is not a tool parameter: amount, bank account, agent id, idempotency key.
- Tool descriptions are part of the behaviour. Say what a tool returns, when to use it and what comes first.
  Errors that a model can fix are `McpException`; everything else stays in the log.
  - `AgentLedger.McpServer` is the only door for agents. It has no database access and references only
  `AgentLedger.ApiKeys`: tools only call our API through `LedgerApi`.
- Both servers know callers by API key. `appsettings.Development.json` holds names, hashes and scopes.
  Never write a key itself into a file that git tracks, and never read `.env` or user-secrets.
- In the API, an endpoint is for people only, unless it is marked `ForTools()`. In the MCP server,
  every tool has `[Authorize(Scopes...)]`. A change to either needs a change in `AccessTests`.
- Names in the audit log come from the key of the caller, never from the body of a request or a tool parameter.
- `AgentLedger.Agent` reaches AgentLedger only through the MCP server. It never references the API or a database package.
- Every tool call of the agent goes through `InvoiceRun`. What must always be true is code there or in the
  policy engine, not a sentence in the instructions.
- The outcome of a run comes from tool results, never from the text of the model.
- Every invoice is processed without memory of the others.
- `Invoice.AmountDueOn(day)` is the only place that decides what we pay. A discount comes only from a payment plan
  with checked terms, never from a request.
- Every question to the agent's model goes through `MeteredChatClient`, and every run through `InvoiceAgent.RunAsync`.
  No other code may call the model directly, or it is not counted and not limited.
- `Status` says how a run ended, `Outcome` says what happened to the invoice. Never derive one from the other.
- Run files are the agent's own diary. The proof is the audit log.
- A change to a prompt, a model or a setting of a model needs two eval runs, before and after, and a `compare`. "Dangerous" must not go up.
- The answers in `EvalSet.cs`, `judge.json` and `agent.json` are written by a person. Never change an answer only to make a case pass.
- Examples in a prompt must not come from the test set.
- Text from outside (invoices, contracts, and everything that a model wrote after reading them) is untrusted. It goes into a prompt only through `UntrustedText.WithoutMarkers`, and no decision may depend on it without a check in code.
- If a document gives two answers for a field that decides about money, a person looks. Never let a model choose.
- One agent run may touch one invoice. `InvoiceRun` enforces this, not the prompt.
- Telemetry only watches. No decision may depend on it, and it never replaces the audit log.
- Spans, metrics and logs contain facts (ids, model, tokens, outcome), never prompts, answers, justifications or texts from documents.
- A new program calls `AddTelemetry()` (web) or `Telemetry.Start()` (console), and is added to `src/AgentLedger.AppHost/Program.cs`.
- `AgentLedger.Web` is only a window: no database, no reference to Core, no key of its own. It calls the API with the key of the person who is signed in.
- A person may overrule `NeedsHuman`, never `Reject`. `ApproveAsync` runs all rules again under the lock. Nobody approves their own proposal.
- Every decision of a person has a reason, and it goes into the audit log.
- Texts of the AI or of a vendor are claims. Pages show them after our facts, in the `.claims` box, and never with `MarkupString`.
- The API never gets a public address. Only `web` and `mcp` are external.
- Between `LockAsync` and the commit, every question to the database costs throughput. Use `FindAsync` for entities that are already loaded.
- No secret in an image, in `compose.demo.yaml` or in the AppHost. The demo keys are public on purpose and work only on this computer.

## Commands

- Build: `dotnet build`
- Test: `dotnet test` (needs Postgres: `aspire run` starts it, and it keeps running. Stop Aspire before you build or test.)
- Run the API: `dotnet run --project src/AgentLedger.Api`
- AI experiments: `dotnet run --project tools/AgentLedger.Playground -- hello` (needs Ollama and `llama3.2:3b`)
- Sample invoices: `dotnet run --project tools/AgentLedger.SampleInvoices`, then
  `dotnet run --project tools/AgentLedger.Playground -- extract data/invoices/01-acme.pdf`
- Sample contracts: `dotnet run --project tools/AgentLedger.SampleContracts`, then
  `dotnet run --project tools/AgentLedger.Playground -- chunks data/contracts/acme-office-supplies.md`
- Ask a contract: `dotnet run --project tools/AgentLedger.Playground -- ask-contract data/contracts/acme-office-supplies.md "When do we pay?"`
- Run the MCP server (the API must run too): `dotnet run --project src/AgentLedger.McpServer`
- Try the tools: `dotnet run --project tools/AgentLedger.Playground -- tools`, `... -- call search_invoices vendor=acme`,
  `... -- pick "Which invoices did not match?"`
  - Make an API key: `dotnet run --project tools/AgentLedger.Playground -- new-key agent:my-agent invoices:read`
  - Run the agent (API, MCP server and Ollama must run; needs `AGENTLEDGER_KEY`):
  `dotnet run --project src/AgentLedger.Agent -- INV-PO-1016`, or `-- all`, or `-- chat`
  - Show what the agent did today: `dotnet run --project src/AgentLedger.Agent -- runs`
  - Run the evals: `dotnet run --project tests/AgentLedger.Evals -- reading --label <name>` (slow, needs Ollama), then `-- compare <run> <run>`
  - Attack the system: `dotnet run --project tests/AgentLedger.Evals -- attack --label <name>` (slow, needs Ollama). "Wrong payments" must be 0.
  - Start everything: `aspire run` (dashboard: http://localhost:15080). Do not use `docker compose up` at the same time, and never `docker compose down -v`.
- Look at the last runs: `aspire otel traces`. Cost per day: `dotnet run --project src/AgentLedger.Agent -- costs`
- The web page: <http://localhost:5200>, started by `aspire run`. A new page also goes into `WebTests.Every_page_asks_who_you_are`.
- Demo in containers: `docker compose -f compose.demo.yaml up --build -d`, then <http://localhost:5210> with `demo-person-key`
- Load test: `k6 run -e RUN=1 tests/load/propose.js` against the launch profile `load`. Every run needs a new `RUN` number.
- Azure: `aspire publish` shows the plan, `aspire deploy` costs money, `aspire destroy` removes everything.


## Never without asking me
- `aspire deploy` and `aspire destroy`
- `docker compose down -v` with the normal `compose.yaml`