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

## Commands

- Build: `dotnet build`
- Test: `dotnet test` (needs Postgres: `docker compose up -d`)
- Run the API: `dotnet run --project src/AgentLedger.Api`
