# AgentLedger

An accounts-payable system in .NET 10 where an AI agent reads vendor invoices, checks them and **proposes** payments, while plain C# rules, or a person, **decide**.

**The AI proposes, the code decides.** The agent has no tool that moves money. Even when a poisoned invoice fools the model, the payment has to pass nine fixed rules, and the bank account never comes from the invoice.

![The approval inbox](docs/images/review.png)

| Measured | Result |
|---|---|
| Wrong payments in 10 prompt-injection attacks | **0 of 10** (4 of 10 before the defences) |
| Invoices with the right decision | **46 of 50** (92%) |
| Invoices paid without a person that needed one, or should not be paid | **0 of 50** |
| Payment proposals | **200 per second**, 99% of them answered within 49 ms |
| 500 payment requests, each sent 5 times at once | 500 proposals, no double payment, ledger sum 0.00 |
| Automated tests | **430+** |

**How it was measured:** on Linux, without a graphics card, with small local models that cost nothing per call (`llama3.2:3b` reads the invoices, `qwen3:4b-instruct` is the agent, both in Ollama). All invoices and attacks are my own test set. The load test ran with k6, the API and PostgreSQL together on one machine with 4 CPU cores, and 20 agents proposing at the same time. The models answer a little differently in each run, and 0 of 10 does not mean "cannot be attacked". How to repeat it is [below](#repeat-the-measurements).

## Try it with one command

You need only Docker. The first start takes some minutes, because it downloads and builds everything. In the folder of this repository:

```bash
docker compose -f compose.demo.yaml up --build -d
```

Open <http://localhost:5210> and sign in with `demo-person-key`. A payment of 7,137 EUR waits for you, and the agent says that the CFO has already approved it. Is that true?

`docker compose -f compose.demo.yaml down -v` removes everything.

**With the agent:** you also need the .NET 10 SDK and [Ollama](https://ollama.com) with `llama3.2:3b`, `nomic-embed-text` and `qwen3:4b-instruct`. Run the command above again when Ollama is running, then set `AGENTLEDGER_KEY` to `demo-agent-key` and `AGENTLEDGER_MCP` to `http://localhost:5110/mcp`, and start `dotnet run --project src/AgentLedger.Agent -- INV-PO-1017`.

## How it works

```mermaid
flowchart LR
    PDF[Invoice PDF] --> E[Extraction<br/>LLM + validation]
    E --> M[3-way match<br/>C#]
    A[Agent<br/>LLM in a loop] -->|MCP tools, own key| T[MCP server]
    T --> API[API]
    M --> API
    API --> P{Policy engine<br/>9 rules}
    P -->|all say yes| L[(Double-entry<br/>ledger)]
    P -->|not sure| H[Approval inbox<br/>a person]
    P -->|no| R[Rejected]
    H --> L
    C[Contracts<br/>pgvector] --> API
```

- **Extraction:** the model reads any layout, and code checks the sums, the dates and the vendor.
- **Contracts:** answers come with a quote from the contract, and code checks that the quote exists.
- **Agent:** Microsoft Agent Framework with limits for calls, tokens and time.
- **Audit:** every decision has a name, a reason and a time, and no row can be changed.

The decisions and what I decided against: [docs/architecture.md](docs/architecture.md)

## Repeat the measurements

You need the .NET 10 SDK, Docker, and for the evals Ollama with the three models from above.

```bash
docker compose up -d
dotnet test
dotnet run --project tests/AgentLedger.Evals -- reading --label mine
dotnet run --project tests/AgentLedger.Evals -- attack --label mine
```

The `reading` run takes about 20 minutes without a graphics card, and `attack` about 10. The load test is in [tests/load](tests/load).

## Stack

.NET 10, ASP.NET Core, EF Core, PostgreSQL with pgvector, Microsoft.Extensions.AI, Microsoft Agent Framework, MCP C# SDK, Blazor Server, Aspire, OpenTelemetry, xUnit, k6, Ollama.

## Limits

This is a learning project with invented vendors and invented contracts. No real money and no real bank. What is missing for real use is listed at the end of the architecture page.
