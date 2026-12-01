# Implementation Report: Enterprise Support & Policy Router

_Generated 2026-11-30. Use this as the starting point for the next refinement session._

The whole spec is now built on .NET 10, in `SupportRouter.slnx`. The solution builds with 0 warnings and 0 errors, and all 33 tests pass.

## What was verified
- **Tests:** they run the real agents and handoff workflow against a scripted fake chat model and keyword-based fake embeddings on in-memory SQLite. They need no network, Docker or Ollama.
- **API smoke run:** I started it in SQLite mode. Creating a session returned 200, and ingest returned a clean 503 because no Ollama is installed here.
- **Not run:** I never ran it against a real LLM, and I didn't start the Aspire AppHost (SQL Server container). The AppHost only builds.

## What's in it
- **Projects:** `Contracts`, `Knowledge`, `Persistence` (with a migration), `Agents`, `Orchestration`, `Api`, `ServiceDefaults`, `AppHost` and `Tests`. The Coordinator hands off to Billing, Compliance or Technical, and each specialist can only search its own documents.
- **Grounding:** `GroundedChatClient` enforces citations in code. With no relevant documentation, the agent gives a fixed "I don't have verified documentation" reply instead of guessing.
- **Persistence:** sessions and handoff audit rows are stored in the database with optimistic concurrency, so a conversation resumes with the right active department on the next request.
- **Tests:** they cover the four acceptance areas from the spec: routing, least-privilege isolation, multi-turn persistence, and grounding with citations. They also cover the chunker, ingestion caching and the HTTP API.
- **Extras:** `README.md`, `.github\copilot-instructions.md` and `src\SupportRouter.Api\SupportRouter.Api.http`.

## Deviations from the spec
- Agent Framework 1.x has no `AgentThread`. I persist the cleaned message history plus the active department instead.
- The framework names handoff tools `handoff_to_N`, not `HandoffToBilling`.
- `GET /api/sessions/{id}/history` requires `userId`, so one user can't read another's session.
- `Microsoft.Agents.AI.Hosting` is preview-only, so I skipped it.
- The tool backends (invoice, policy, service status) are fake in-memory samples.
- There's no authentication. `userId` is caller-supplied and only checked for session ownership.

## To run it yourself
1. Pull the Ollama models: `ollama pull llama3.2` and `ollama pull nomic-embed-text`.
2. Docker-free:
   ```powershell
   $env:Persistence__Provider = "Sqlite"
   dotnet run --project src/SupportRouter.Api
   ```
   Then call `POST /api/knowledge/ingest` once to seed the sample policies. Scalar is at `http://localhost:5178/scalar`, or use the `.http` file.
3. Full stack with SQL Server and the Aspire dashboard (needs Docker): `dotnet run --project src/SupportRouter.AppHost`.

## Notes
- The `automated-risk-and-compliance-reviewer` folder in the repo root was not touched.
- No git commits were made.

## Suggested next steps
- Run end-to-end against a real Ollama model and tune the agent instructions and `MinRelevanceScore`.
- Start the AppHost with Docker and verify the SQL Server migration path.
- Replace the fake tool backends and add real authentication.
