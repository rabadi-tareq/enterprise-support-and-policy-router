# Repo 2: Enterprise Support & Policy Router — Architecture & Implementation Spec

**Version:** 2.0 (Standalone — Copilot Execution Ready)  
**Date:** 2026-11-30  
**Target Stack:** .NET 10 (`net10.0`), C# 14, Microsoft Agent Framework (`Microsoft.Agents.AI`, `Microsoft.Agents.AI.Workflows`), `Microsoft.Extensions.AI`, `Microsoft.Extensions.VectorData.Abstractions`, EF Core / SQL Server, OpenTelemetry / .NET Aspire, xUnit  
**Business Value:** Deflects Tier-1/Tier-2 operational load by routing requests to domain specialists while preventing hallucinations via grounded RAG and enforcing least-privilege data access per department.

---

## 1. Baseline & Cross-Cutting Standards

### 1.1 Core Technical Standards
* **Runtime & Hosting:** `.NET 10` (`net10.0`), C# 14, ASP.NET Core Minimal APIs + .NET Aspire AppHost (orchestrating API + SQL Server container).
* **Model Abstraction:** All LLM and embedding calls MUST target `Microsoft.Extensions.AI` (`IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>`). Never couple domain logic directly to OpenAI, Azure OpenAI, or Ollama SDKs.
* **Agent Framework:** Build exclusively on Microsoft Agent Framework 1.0 (`Microsoft.Agents.AI`, `Microsoft.Agents.AI.Hosting`, `Microsoft.Agents.AI.Workflows`). **Do not use Semantic Kernel.**
* **Determinism & Testing:** xUnit with mocked `IChatClient` and mocked embeddings for all unit tests (zero network calls, 100% deterministic). Live-model integration tests MUST be gated behind `[Trait("Category", "LiveLLM")]` and an environment variable (`RUN_LIVE_LLM_TESTS=true`).

### 1.2 Standard Configuration (`appsettings.json`)
Support seamless provider switching so local development runs free on Ollama while staging/production can target Azure OpenAI or OpenAI with zero code changes:

```json
{
  "AI": {
    "Provider": "Ollama",
    "ModelId": "llama3.2",
    "EmbeddingModelId": "nomic-embed-text",
    "Ollama": {
      "Endpoint": "http://localhost:11434"
    },
    "OpenAI": {
      "ApiKey": "",
      "Endpoint": ""
    },
    "AzureOpenAI": {
      "Endpoint": "",
      "DeploymentName": "",
      "UseManagedIdentity": true
    },
    "Guardrails": {
      "MaxTurns": 8,
      "RequestTimeoutSeconds": 60,
      "EnableSensitiveDataLogging": false
    }
  }
}
```

### 1.3 Observability & .NET Aspire Wiring
* Register OpenTelemetry via `SupportRouter.ServiceDefaults` (standard Aspire template).
* Enable `IChatClient` OpenTelemetry middleware (`UseOpenTelemetry()`) and Microsoft Agent Framework tracing so the Aspire Dashboard captures:
  * Span hierarchy: HTTP Request -> Handoff Workflow -> Coordinator/Specialist Agent -> Vector Retrieval -> SQL Persistence.
  * Metrics: `gen_ai.client.token.usage`, `gen_ai.client.operation.duration`, handoff counts, and retrieval hit/miss counters.

---

## 2. Architecture, Packages & Solution Structure

* **Pattern:** Stateful Handoff Orchestration + Scoped RAG Context Providers + Persistent `AgentThread`.
* **Flow:** User query -> Triage/Coordinator Agent -> Dynamic handoff to Specialist Agent (`Billing`, `Compliance`, or `Technical`) -> Scoped vector retrieval -> Grounded response with source citations -> Persisted `AgentThread`.
* **Core Packages:** `Microsoft.Agents.AI`, `Microsoft.Agents.AI.Workflows`, `Microsoft.Extensions.AI`, `Microsoft.Extensions.VectorData.Abstractions`, `Microsoft.EntityFrameworkCore.SqlServer`, `Aspire.Hosting.SqlServer`.

```text
src/
  SupportRouter.AppHost/          # .NET Aspire (API + SQL Server container)
  SupportRouter.ServiceDefaults/  # OpenTelemetry & resilience
  SupportRouter.Api/              # Session-aware Minimal API
  SupportRouter.Contracts/        # DTOs, citations, handoff enums
  SupportRouter.Orchestration/    # Handoff workflow & routing middleware
  SupportRouter.Agents/           # Coordinator + Billing, Compliance, Technical specialists
  SupportRouter.Knowledge/        # Document chunking + scoped vector store providers
  SupportRouter.Persistence/      # EF Core DbContext for AgentThread & Handoff audits
tests/
  SupportRouter.Tests/            # Routing accuracy, isolation & persistence tests
```

---

## 3. Data Contracts & Interfaces (`SupportRouter.Contracts`)

```csharp
public enum Department { Coordinator, Billing, Compliance, Technical }

public sealed record Citation(
    string DocumentId,
    string DocumentTitle,
    string Section,
    float RelevanceScore);

public sealed record SupportTurnRequest(
    string UserId,
    string Message);

public sealed record SupportTurnResponse(
    string SessionId,
    Department ActiveDepartment,
    string Reply,
    IReadOnlyList<Citation> Citations,
    bool HandoffOccurred);

public sealed record KnowledgeChunk(
    string ChunkId,
    Department Scope,
    string DocumentId,
    string DocumentTitle,
    string Section,
    string Content);

public interface IScopedKnowledgeProvider
{
    Department AllowedScope { get; }
    Task<IReadOnlyList<(KnowledgeChunk Chunk, float Score)>> SearchAsync(
        string query, int topK = 3, CancellationToken ct = default);
}

public interface IThreadPersistenceStore
{
    Task<string?> LoadSerializedThreadAsync(string sessionId, CancellationToken ct);
    Task SaveSerializedThreadAsync(string sessionId, string userId, Department activeDept, string serializedState, CancellationToken ct);
    Task RecordHandoffAsync(string sessionId, Department from, Department to, string reason, CancellationToken ct);
}
```

---

## 4. Specialist Boundaries & Tool Signatures (`SupportRouter.Agents`)

Strict least-privilege isolation is enforced by Dependency Injection and per-agent tool registration:

* **`CoordinatorAgent`:** Zero RAG access, zero domain write tools. Only has handoff tools: `HandoffToBilling`, `HandoffToCompliance`, `HandoffToTechnical`.
* **`BillingAgent`:** Bound ONLY to `IScopedKnowledgeProvider` where `AllowedScope == Department.Billing` + read-only tool `GetInvoiceSummaryAsync(string accountId)`. Cannot access Compliance or Technical indexes.
* **`ComplianceAgent`:** Bound ONLY to `Department.Compliance` knowledge index (retention policies, SOC2/HIPAA FAQs) + read-only tool `GetPolicyVersionAsync(string policyCode)`.
* **`TechnicalAgent`:** Bound ONLY to `Department.Technical` knowledge index (API docs, troubleshooting runbooks) + read-only tool `CheckServiceStatusAsync(string serviceName)`.

---

## 5. Minimal API Endpoints (`SupportRouter.Api`)

* `POST /api/sessions` — Creates a new persistent support session, returns `{ "sessionId": "..." }`.
* `POST /api/sessions/{sessionId}/messages` — Loads `AgentThread` from SQL Server, runs Handoff workflow, saves updated `AgentThread`, returns `SupportTurnResponse`.
* `GET /api/sessions/{sessionId}/history` — Returns conversation turns and handoff audit trail.
* `POST /api/knowledge/ingest` — Seeds/re-indexes sample markdown policies into department-scoped vector collections.

---

## 6. Persistence Schema (`SupportRouter.Persistence` — EF Core / SQL Server)

```csharp
public sealed class AgentSessionEntity
{
    public string SessionId { get; set; } = default!; // PK
    public string UserId { get; set; } = default!;
    public Department ActiveDepartment { get; set; } = Department.Coordinator;
    public string SerializedThreadJson { get; set; } = default!;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = default!; // Optimistic concurrency
}

public sealed class HandoffAuditEntity
{
    public long Id { get; set; } // PK
    public string SessionId { get; set; } = default!; // FK -> AgentSessionEntity
    public Department FromDepartment { get; set; }
    public Department ToDepartment { get; set; }
    public string Reason { get; set; } = default!;
    public DateTimeOffset OccurredAtUtc { get; set; }
}
```

---

## 7. Agent Rules & Guardrails

* **Grounding Rule:** Specialist agents MUST cite at least one `Citation` returned by their `IScopedKnowledgeProvider`. If search returns no chunks above `0.70` similarity, the agent MUST reply that it lacks verified policy documentation and offer human escalation rather than guessing.
* **Cross-Department Re-Routing:** If a user switches topics mid-thread (e.g., from Billing to Compliance), the specialist hands control back to `CoordinatorAgent` with a structured `HandoffAuditEntity` record.

---

## 8. Test Matrix (`SupportRouter.Tests`)

* **T2.1 — Routing Accuracy:** Verify Coordinator hands off billing, compliance, and technical intents to the correct specialist and logs `HandoffAuditEntity`.
* **T2.2 — Least-Privilege Isolation:** Verify `BillingAgent` toolset and `IScopedKnowledgeProvider` cannot retrieve `Department.Compliance` chunks even when prompted directly.
* **T2.3 — Multi-Turn Persistence:** Execute Turn 1, dispose DI scope, execute Turn 2 with same `sessionId`, verify `AgentThread` state and `ActiveDepartment` survive across requests.
* **T2.4 — Citation Enforcement:** Verify `SupportTurnResponse.Citations` is populated from retrieved chunks and empty-retrieval triggers the safe fallback message.

---

## 9. Copilot Execution Pack (Visual Studio Plan & Agent Modes)

### 9.1 Ordered Vertical-Slice Implementation Phases
Feed this spec to Copilot in **Plan Mode** first, then execute these 5 vertical slices in **Agent Mode**, verifying `dotnet build` and `dotnet test` after every phase:

1. **Phase 1 — Solution Scaffold & Contracts:** Create `.sln`, `SupportRouter.AppHost` (with SQL Server container), `SupportRouter.ServiceDefaults`, `SupportRouter.Contracts`, and the `appsettings.json` provider factory (`IChatClient` + `IEmbeddingGenerator` DI extensions).
2. **Phase 2 — Persistence & Scoped RAG Core:** Build `SupportRouter.Persistence` (EF Core `DbContext`, migrations/schema, `IThreadPersistenceStore`) and `SupportRouter.Knowledge` (sample department markdown docs, chunker, and scoped `IScopedKnowledgeProvider`). Add unit tests for isolation and persistence first.
3. **Phase 3 — Agents & Handoff Orchestration:** Implement `SupportRouter.Agents` (`CoordinatorAgent`, `BillingAgent`, `ComplianceAgent`, `TechnicalAgent`) with strict DI scope boundaries, and wire the Handoff workflow in `SupportRouter.Orchestration`.
4. **Phase 4 — Minimal API & Aspire Integration:** Wire session, message, history, and ingest endpoints in `SupportRouter.Api`, OpenTelemetry spans, `.http` request files, and OpenAPI/Scalar UI so the repo runs end-to-end via `dotnet run --project src/SupportRouter.AppHost`.
5. **Phase 5 — Tests & README:** Complete xUnit mocked test matrix (T2.1–T2.4) and write a hiring-manager-friendly `README.md` with handoff diagram, business value, and 3-command quickstart.

### 9.2 Explicit Out-of-Scope Guardrails
* **NO Semantic Kernel** packages (`Microsoft.SemanticKernel.*`).
* **NO frontend UI frameworks** (no Blazor/Angular/React); provide `.http` files and OpenAPI/Scalar UI.
* **NO hardcoded API keys, connection strings, or live external calls** inside unit tests.
* **NO unrequested cloud provisioning scripts** (no Bicep/Terraform); local .NET Aspire AppHost is the runtime target.

### 9.3 Drop-In `.github/copilot-instructions.md`
Save this block at `.github/copilot-instructions.md` in the repository root before starting Copilot Agent Mode:

```markdown
# Repository Engineering Instructions for GitHub Copilot

## Tech Stack & Strict Rules
- Target `.NET 10` (`net10.0`) and C# 14 with nullable reference types enabled and file-scoped namespaces.
- Use `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`) and Microsoft Agent Framework (`Microsoft.Agents.AI`, `Microsoft.Agents.AI.Workflows`).
- NEVER introduce `Microsoft.SemanticKernel` packages or legacy OpenAI wrappers.
- Enforce department least-privilege boundaries via DI and scoped `IScopedKnowledgeProvider` filters in C#—never rely solely on prompt instructions for data isolation.

## Architecture & Style
- Follow vertical-slice modularity. Keep contracts in `SupportRouter.Contracts` as immutable `sealed record` types.
- Use ASP.NET Core Minimal APIs with typed results (`Results<Ok<T>, ProblemHttpResult>`).
- Every agent call, vector query, and DB operation must propagate `CancellationToken` and emit OpenTelemetry spans.

## Testing Standards
- Use xUnit. All unit tests MUST mock `IChatClient` and embeddings so `dotnet test` runs offline, deterministically, and in under 5 seconds.
- Tag any live-model tests with `[Trait("Category", "LiveLLM")]`.
- After every phase, run `dotnet build` and `dotnet test` and fix all warnings/errors before moving on.
```