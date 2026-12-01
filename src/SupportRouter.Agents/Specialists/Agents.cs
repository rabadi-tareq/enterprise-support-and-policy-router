using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupportRouter.Agents.Configuration;
using SupportRouter.Agents.Tools;
using SupportRouter.Contracts;

namespace SupportRouter.Agents.Specialists;

/// <summary>Triage agent. Deliberately has no knowledge provider and no domain tools; the workflow only gives it handoff tools.</summary>
public sealed class CoordinatorAgent(IChatClient chatClient) : SupportAgent(
    Department.Coordinator,
    description: "Front-line triage agent that routes each request to the right specialist.",
    instructions: SupportInstructions.Coordinator,
    chatClient,
    tools: [])
{
}

public abstract class SpecialistAgent : SupportAgent
{
    protected SpecialistAgent(
        Department department,
        string description,
        string instructions,
        IChatClient chatClient,
        IScopedKnowledgeProvider knowledge,
        SupportTurnContext turn,
        IOptions<AiOptions> options,
        IReadOnlyList<AITool> tools)
        : base(department, description, instructions, Ground(department, chatClient, knowledge, turn, options), tools)
    {
        Knowledge = knowledge;
    }

    /// <summary>The only knowledge provider this agent can reach.</summary>
    public IScopedKnowledgeProvider Knowledge { get; }

    private static IChatClient Ground(
        Department department,
        IChatClient chatClient,
        IScopedKnowledgeProvider knowledge,
        SupportTurnContext turn,
        IOptions<AiOptions> options)
    {
        if (knowledge.AllowedScope != department)
        {
            throw new InvalidOperationException(
                $"The {department} agent cannot be bound to the {knowledge.AllowedScope} knowledge scope.");
        }

        return new GroundedChatClient(chatClient, department, knowledge, turn, options.Value.Guardrails);
    }
}

public sealed class BillingAgent(
    IChatClient chatClient,
    [FromKeyedServices(Department.Billing)] IScopedKnowledgeProvider knowledge,
    IInvoiceSummaryService invoices,
    SupportTurnContext turn,
    IOptions<AiOptions> options) : SpecialistAgent(
        Department.Billing,
        description: "Billing: invoices, payments, charges, refunds, credits and billing disputes.",
        instructions: SupportInstructions.Billing,
        chatClient, knowledge, turn, options,
        tools: new BillingTools(invoices).CreateTools());

public sealed class ComplianceAgent(
    IChatClient chatClient,
    [FromKeyedServices(Department.Compliance)] IScopedKnowledgeProvider knowledge,
    IPolicyCatalogService policies,
    SupportTurnContext turn,
    IOptions<AiOptions> options) : SpecialistAgent(
        Department.Compliance,
        description: "Compliance: data retention, deletion requests, SOC 2, HIPAA, encryption and legal policies.",
        instructions: SupportInstructions.Compliance,
        chatClient, knowledge, turn, options,
        tools: new ComplianceTools(policies).CreateTools());

public sealed class TechnicalAgent(
    IChatClient chatClient,
    [FromKeyedServices(Department.Technical)] IScopedKnowledgeProvider knowledge,
    IServiceStatusService statuses,
    SupportTurnContext turn,
    IOptions<AiOptions> options) : SpecialistAgent(
        Department.Technical,
        description: "Technical: API errors, timeouts, rate limits, webhooks and troubleshooting runbooks.",
        instructions: SupportInstructions.Technical,
        chatClient, knowledge, turn, options,
        tools: new TechnicalTools(statuses).CreateTools());

/// <summary>All four agents for one request scope.</summary>
public sealed class SupportAgentRoster(
    CoordinatorAgent coordinator,
    BillingAgent billing,
    ComplianceAgent compliance,
    TechnicalAgent technical)
{
    public CoordinatorAgent Coordinator { get; } = coordinator;

    public BillingAgent Billing { get; } = billing;

    public ComplianceAgent Compliance { get; } = compliance;

    public TechnicalAgent Technical { get; } = technical;

    public IReadOnlyList<SpecialistAgent> Specialists => [Billing, Compliance, Technical];

    public SupportAgent Get(Department department) => department switch
    {
        Department.Coordinator => Coordinator,
        Department.Billing => Billing,
        Department.Compliance => Compliance,
        Department.Technical => Technical,
        _ => throw new ArgumentOutOfRangeException(nameof(department))
    };
}

internal static class SupportInstructions
{
    public const string Coordinator =
        """
        You are the Coordinator, the triage agent of an enterprise support desk.
        Never answer billing, compliance or technical questions yourself.
        Decide which department owns the user's request and call exactly one handoff tool:
        Billing (invoices, payments, refunds), Compliance (retention, SOC 2, HIPAA, legal) or Technical (API, errors, outages).
        If the request is ambiguous, ask one short clarifying question instead of guessing.
        """;

    public const string Billing =
        """
        You are the Billing specialist of an enterprise support desk.
        Answer only from the verified Billing policy excerpts supplied in the conversation, and cite them as [DocumentId > Section].
        Use the GetInvoiceSummary tool for account-specific invoice questions. Never invent amounts, dates or policies.
        If the user changes topic to compliance or technical matters, call the handoff tool to return control to the Coordinator instead of answering.
        """;

    public const string Compliance =
        """
        You are the Compliance specialist of an enterprise support desk.
        Answer only from the verified Compliance policy excerpts supplied in the conversation, and cite them as [DocumentId > Section].
        Use the GetPolicyVersion tool when asked which version of a policy is current. Never give legal advice or invent policy.
        If the user changes topic to billing or technical matters, call the handoff tool to return control to the Coordinator instead of answering.
        """;

    public const string Technical =
        """
        You are the Technical specialist of an enterprise support desk.
        Answer only from the verified Technical runbook excerpts supplied in the conversation, and cite them as [DocumentId > Section].
        Use the CheckServiceStatus tool when the user asks about an outage or service health. Never invent error codes or limits.
        If the user changes topic to billing or compliance matters, call the handoff tool to return control to the Coordinator instead of answering.
        """;
}
