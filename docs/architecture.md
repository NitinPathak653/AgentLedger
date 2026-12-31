# Architecture

## The one rule

The AI proposes, the code decides. Everything below follows from it.

| Project | Job | What it must not know |
|---|---|---|
| `Core` | Domain, ledger, policy engine | AI, HTTP, databases |
| `AI` | Reading, contracts, explanations | The database |
| `Api` | The only program with access to the database | |
| `McpServer` | Tools for agents | The database, the rules |
| `Agent` | A model in a loop, as a client of the MCP server | The API, the database |
| `Web` | The approval inbox | The database, any key of its own |

## One payment

1. The agent calls `propose_payment` with an invoice id and a reason. There is no parameter for an amount or a bank account.
2. The API opens a transaction and takes two locks: for this agent, and for this vendor.
3. It loads the amount from the invoice and the bank account from our own vendor table.
4. Nine rules answer. The strictest answer wins.
5. If all say yes, the payment is written to the ledger in the same transaction. If not, it waits for a person or is rejected.
6. When a person approves, all rules run again. A person can overrule "not sure", never "no".

## Decisions

| Decision | Instead of | Why | The price |
|---|---|---|---|
| The agent only proposes | A tool that pays | A model can be fooled. A rule cannot be talked into something | A person has work with large payments |
| Locks per agent and per vendor | Optimistic retries | A daily budget and a duplicate check must be right, not only probable | One agent is limited to about 60 proposals per second |
| Idempotency key and a unique index | Only one of them | The key gives a friendly answer, the index gives the guarantee | One more table |
| MCP over the API | MCP with its own database access | No tool can go around the rules | One more hop |
| pgvector in Postgres | A separate vector database | One database, one backup, and filters by vendor in SQL | Not made for many millions of vectors |
| Quotes checked by code | Trusting the citations of the model | A small model invents quotes | Sometimes "not found", although the answer exists |
| Small local models | A large hosted model | Free, private, and the evals show where they are good enough | Slow, and more invoices go to a person |
| API without a public address | API behind a login | The smallest possible door | No PDF upload in the cloud yet |
| At most one copy of each app | Automatic scaling | Blazor keeps its state in memory | A short break during a deployment |

## What I would change for real use

- A private network and a managed identity for the database, and a sign-in with Entra ID in place of API keys
- A queue for incoming invoices, so that a slow model never blocks an upload
- A running total for each agent and day, so that the time under the lock does not grow
- Two signatures above a limit
- The original PDF next to the facts in the inbox
