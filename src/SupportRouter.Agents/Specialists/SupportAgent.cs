using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using SupportRouter.Contracts;

namespace SupportRouter.Agents.Specialists;

/// <summary>Base for the four agents. Wraps a <see cref="ChatClientAgent"/> with OpenTelemetry tracing.</summary>
public abstract class SupportAgent
{
    protected SupportAgent(
        Department department,
        string description,
        string instructions,
        IChatClient chatClient,
        IReadOnlyList<AITool> tools)
    {
        Department = department;
        Tools = tools;

        var agent = new ChatClientAgent(chatClient, new ChatClientAgentOptions
        {
            Id = department.ToString(),
            Name = department.ToString(),
            Description = description,
            ChatOptions = new ChatOptions
            {
                Instructions = instructions,
                Tools = [.. tools]
            }
        });

        Agent = agent.AsBuilder().UseOpenTelemetry(SupportTelemetry.AiSourceName).Build();
    }

    public Department Department { get; }

    public AIAgent Agent { get; }

    /// <summary>Domain tools registered on this agent (handoff tools are added by the workflow).</summary>
    public IReadOnlyList<AITool> Tools { get; }

    /// <summary>The handoff description other agents see when deciding whether to route here.</summary>
    public string HandoffDescription => Agent.Description ?? Department.ToString();
}
