using Microsoft.Agents.AI.Workflows;
using SupportRouter.Agents.Specialists;
using SupportRouter.Contracts;

namespace SupportRouter.Orchestration;

/// <summary>
/// Builds the handoff graph: Coordinator -> any specialist, and every specialist -> Coordinator.
/// Specialists never hand off to each other directly, so a topic change always passes back through triage.
/// </summary>
public sealed class HandoffWorkflowFactory(SupportAgentRoster roster)
{
    public const string ReturnToCoordinatorReason =
        "The user's request is outside your department or the topic changed. Return control to the Coordinator so it can route to the right specialist.";

    public static string RouteReason(Department target) => target switch
    {
        Department.Billing => "Route here for invoices, payments, charges, refunds, credits and billing disputes.",
        Department.Compliance => "Route here for data retention, deletion requests, SOC 2, HIPAA, encryption and legal policy questions.",
        Department.Technical => "Route here for API errors, timeouts, rate limits, webhooks, outages and troubleshooting.",
        _ => throw new ArgumentOutOfRangeException(nameof(target))
    };

    public Workflow Build(Department startingDepartment)
    {
        var start = roster.Get(startingDepartment).Agent;
        var builder = AgentWorkflowBuilder.CreateHandoffBuilderWith(start);

        foreach (var specialist in roster.Specialists)
        {
            builder.WithHandoff(roster.Coordinator.Agent, specialist.Agent, RouteReason(specialist.Department));
            builder.WithHandoff(specialist.Agent, roster.Coordinator.Agent, ReturnToCoordinatorReason);
        }

        return builder.Build();
    }

    /// <summary>Maps a workflow executor id (agent name + suffix) back to its department; null for framework executors.</summary>
    public static Department? DepartmentFromExecutorId(string? executorId)
    {
        if (string.IsNullOrEmpty(executorId))
        {
            return null;
        }

        foreach (var department in Enum.GetValues<Department>())
        {
            var name = department.ToString();
            if (executorId.Equals(name, StringComparison.Ordinal) || executorId.StartsWith(name + "_", StringComparison.Ordinal))
            {
                return department;
            }
        }

        return null;
    }
}
