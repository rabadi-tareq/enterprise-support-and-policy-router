# Copilot instructions

This repo is a .NET 10 multi-agent support router built on Microsoft Agent Framework (`Microsoft.Agents.AI` 1.x) with handoff orchestration, department-scoped RAG, EF Core persistence and .NET Aspire.

## Architecture rules
- Layers: `Contracts` <- `Knowledge` <- `Persistence`/`Agents` <- `Orchestration` <- `Api`; `AppHost` and `ServiceDefaults` are Aspire plumbing. Do not add upward references.
- Prefer `Microsoft.Extensions.AI` abstractions (`IChatClient`, `IEmbeddingGenerator`) over provider SDK types. The provider is chosen by configuration (`AI:Provider`: Ollama, OpenAI, AzureOpenAI).
- Least privilege is enforced in code: every specialist gets only its own keyed `IScopedKnowledgeProvider` and its own tools. The Coordinator has neither. Never add cross-department access.
- Grounding is enforced in `GroundedChatClient`, not only in prompts. Specialists must cite sources and fall back to `GroundingMessages.NoVerifiedDocumentation` when retrieval is below `Guardrails:MinRelevanceScore`.
- Conversation state is persisted per session (`IThreadPersistenceStore`) with optimistic concurrency; handoffs are audited from workflow events.

## Code style
- File-scoped namespaces, nullable reference types on, `async`/`await` with `CancellationToken` on every public async API, no `.Result`/`.Wait()`.
- Constructor injection only; no service locator. Use options classes for configuration.
- Warnings are errors. Package versions live in `Directory.Packages.props` (central package management); do not put versions in csproj files.
- Use structured logging and the `SupportRouter` / `SupportRouter.AI` ActivitySources and Meter in `SupportTelemetry`. Never log secrets or raw prompt content unless `EnableSensitiveDataLogging` is on.

## Testing
- xUnit. Tests run the real agents and handoff workflow with a scripted `IChatClient` and keyword embeddings (see `tests/SupportRouter.Tests/Infrastructure`) on SQLite in memory. No network, no Docker.
- New behaviour needs a test; keep tests deterministic.
- Run: `dotnet test`.
