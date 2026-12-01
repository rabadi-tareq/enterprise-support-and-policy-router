# Enterprise Support & Policy Router

A .NET 10 multi-agent support system. A **Coordinator** agent classifies each customer request and hands the conversation to a **Billing**, **Compliance** or **Technical** specialist. Each specialist answers only from its own department's documents (scoped RAG), cites its sources, and refuses to guess when it has no verified documentation. Conversations persist across requests and every handoff is audited.

Built with Microsoft Agent Framework (handoff orchestration), Microsoft.Extensions.AI, EF Core + SQL Server, OpenTelemetry and .NET Aspire. Runs fully local with Ollama.

## Why it matters
- **Fewer misrouted tickets**: intent routing is an explicit, testable workflow, not a prompt hope.
- **Safe by construction**: least privilege (each agent only reaches its own knowledge scope and tools) and grounding (cite or decline) are enforced in code, not just in prompts.
- **Auditable**: every handoff is recorded with from/to/reason; every answer carries citations; telemetry flows to the Aspire dashboard.
- **Provider-neutral**: switch between Ollama, OpenAI and Azure OpenAI by configuration.

## How it works

```mermaid
flowchart LR
	U[Customer] --> API[POST /api/sessions/id/messages]
	API --> C[Coordinator]
	C -- handoff --> B[Billing]
	C -- handoff --> P[Compliance]
	C -- handoff --> T[Technical]
	B & P & T -- return --> C
	B --- KB[(Billing docs)]
	P --- KP[(Compliance docs)]
	T --- KT[(Technical docs)]
	API --> DB[(SQL Server: sessions, handoff audit, embeddings)]
```

1. Each turn loads the session's history and active department from the database and resumes the workflow at that agent.
2. `GroundedChatClient` retrieves from the agent's own scoped provider first. Evidence is injected and recorded as citations; with no evidence the domain tools are withheld and the reply becomes a safe fallback (unless the agent hands off elsewhere).
3. The updated conversation, active department and handoff audit rows are saved with optimistic concurrency.

## Quickstart

Prerequisites: .NET 10 SDK, [Ollama](https://ollama.com) with `ollama pull llama3.2` and `ollama pull nomic-embed-text`.

**Docker-free (SQLite):**
```powershell
$env:Persistence__Provider = "Sqlite"
dotnet run --project src/SupportRouter.Api
```
Open the Scalar UI at `http://localhost:5178/scalar`, or use `src/SupportRouter.Api/SupportRouter.Api.http`. Call `POST /api/knowledge/ingest` once to seed the sample policies.

**Full stack (SQL Server container + Aspire dashboard, needs Docker):**
```powershell
dotnet run --project src/SupportRouter.AppHost
```

**Tests** (no network, no Docker, no model needed):
```powershell
dotnet test
```

## Configuration
The `AI` section of `src/SupportRouter.Api/appsettings.json` selects `Provider` (`Ollama`, `OpenAI`, `AzureOpenAI`), model ids and guardrails (`MaxTurns`, `RequestTimeoutSeconds`, `MinRelevanceScore`, `RetrievalTopK`). Use user secrets or environment variables for API keys; Azure OpenAI defaults to managed identity.

## API
| Method | Route | Purpose |
|---|---|---|
| POST | `/api/sessions` | Create a session `{ userId }` |
| POST | `/api/sessions/{id}/messages` | Run one turn `{ userId, message }` -> reply, active department, citations, handoff flag |
| GET | `/api/sessions/{id}/history?userId=` | Conversation and handoff audit trail |
| POST | `/api/knowledge/ingest` | Seed/re-index sample documents (embeddings are cached by content hash) |

## Project layout
| Project | Responsibility |
|---|---|
| `Contracts` | DTOs, `Department`, abstractions, telemetry names |
| `Knowledge` | Markdown chunking, in-memory cosine vector index, scoped providers, ingestion |
| `Persistence` | EF Core context, migrations, session store, embedding cache |
| `Agents` | Coordinator/specialist agents, tools, `GroundedChatClient`, AI provider factory |
| `Orchestration` | Handoff workflow graph, conversation service, serialization |
| `Api` | Minimal API, startup initialisation |
| `AppHost` / `ServiceDefaults` | Aspire orchestration, OpenTelemetry, health, resilience |

## Known limitations / deviations from the spec
- Agent Framework 1.x replaced `AgentThread` with `AgentSession`; this project persists the sanitised message history plus the active department instead.
- Handoff tools are auto-named `handoff_to_N` by the framework (not `HandoffToBilling`); the reason text is the tool description.
- Domain tools (`GetInvoiceSummary`, `GetPolicyVersion`, `CheckServiceStatus`) use fake in-memory backends. Real ones must authorise per user.
- No authentication: `userId` is caller-supplied and only checked for session ownership. Add real auth before any production use.
- `GET history` requires `userId` (an addition to prevent cross-user reads).
- The vector index is in-memory (rebuilt from the SQL embedding cache at startup); swap in a real vector store for large corpora.
- `Microsoft.Agents.AI.Hosting` is preview-only and not used.
