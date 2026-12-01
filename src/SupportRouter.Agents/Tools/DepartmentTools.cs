using System.ComponentModel;
using Microsoft.Extensions.AI;

namespace SupportRouter.Agents.Tools;

public sealed class BillingTools(IInvoiceSummaryService invoices)
{
    [Description("Read-only. Returns the latest invoice summary (invoice id, amount due, due date, status) for a billing account id such as ACC-1001.")]
    public async Task<string> GetInvoiceSummaryAsync(
        [Description("Billing account id, format ACC-1234.")] string accountId,
        CancellationToken ct = default)
    {
        var summary = await invoices.GetInvoiceSummaryAsync(accountId, ct);
        return summary is null
            ? ToolResults.NotFound("invoice", accountId)
            : System.Text.Json.JsonSerializer.Serialize(summary);
    }

    public IReadOnlyList<AITool> CreateTools() =>
        [AIFunctionFactory.Create(GetInvoiceSummaryAsync, name: "GetInvoiceSummary")];
}

public sealed class ComplianceTools(IPolicyCatalogService policies)
{
    [Description("Read-only. Returns the current version and effective date of a compliance policy by policy code such as RET-001.")]
    public async Task<string> GetPolicyVersionAsync(
        [Description("Policy code, for example RET-001, SEC-002 or HIP-001.")] string policyCode,
        CancellationToken ct = default)
    {
        var policy = await policies.GetPolicyVersionAsync(policyCode, ct);
        return policy is null
            ? ToolResults.NotFound("policy", policyCode)
            : System.Text.Json.JsonSerializer.Serialize(policy);
    }

    public IReadOnlyList<AITool> CreateTools() =>
        [AIFunctionFactory.Create(GetPolicyVersionAsync, name: "GetPolicyVersion")];
}

public sealed class TechnicalTools(IServiceStatusService statuses)
{
    [Description("Read-only. Returns the current operational status of a platform service: api, webhooks, dashboard or auth.")]
    public async Task<string> CheckServiceStatusAsync(
        [Description("Service name: api, webhooks, dashboard or auth.")] string serviceName,
        CancellationToken ct = default)
    {
        var status = await statuses.CheckServiceStatusAsync(serviceName, ct);
        return status is null
            ? ToolResults.NotFound("service", serviceName)
            : System.Text.Json.JsonSerializer.Serialize(status);
    }

    public IReadOnlyList<AITool> CreateTools() =>
        [AIFunctionFactory.Create(CheckServiceStatusAsync, name: "CheckServiceStatus")];
}
