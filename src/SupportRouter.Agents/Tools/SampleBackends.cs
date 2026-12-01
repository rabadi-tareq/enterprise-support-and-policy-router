using System.Globalization;
using System.Text.RegularExpressions;

namespace SupportRouter.Agents.Tools;

public sealed record InvoiceSummary(
    string AccountId,
    string LatestInvoiceId,
    decimal AmountDue,
    string Currency,
    DateOnly DueDate,
    string Status);

public sealed record PolicyVersion(
    string PolicyCode,
    string Title,
    string Version,
    DateOnly EffectiveDate);

public sealed record ServiceStatus(
    string ServiceName,
    string State,
    string Detail);

/// <summary>Read-only data source for the Billing agent. Real implementations must scope lookups to the authenticated customer.</summary>
public interface IInvoiceSummaryService
{
    Task<InvoiceSummary?> GetInvoiceSummaryAsync(string accountId, CancellationToken ct);
}

public interface IPolicyCatalogService
{
    Task<PolicyVersion?> GetPolicyVersionAsync(string policyCode, CancellationToken ct);
}

public interface IServiceStatusService
{
    Task<ServiceStatus?> CheckServiceStatusAsync(string serviceName, CancellationToken ct);
}

public sealed partial class SampleInvoiceSummaryService : IInvoiceSummaryService
{
    private static readonly Dictionary<string, InvoiceSummary> Invoices = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ACC-1001"] = new("ACC-1001", "INV-2026-0042", 1250.00m, "USD", new DateOnly(2026, 12, 15), "Open"),
        ["ACC-1002"] = new("ACC-1002", "INV-2026-0043", 0m, "USD", new DateOnly(2026, 11, 15), "Paid"),
        ["ACC-1003"] = new("ACC-1003", "INV-2026-0044", 310.50m, "EUR", new DateOnly(2026, 11, 1), "Overdue")
    };

    [GeneratedRegex(@"^ACC-\d{4}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AccountIdPattern();

    public Task<InvoiceSummary?> GetInvoiceSummaryAsync(string accountId, CancellationToken ct)
    {
        var key = accountId?.Trim() ?? string.Empty;
        return Task.FromResult(AccountIdPattern().IsMatch(key) && Invoices.TryGetValue(key, out var summary) ? summary : null);
    }
}

public sealed class SamplePolicyCatalogService : IPolicyCatalogService
{
    private static readonly Dictionary<string, PolicyVersion> Policies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RET-001"] = new("RET-001", "Data Retention Policy", "3.2", new DateOnly(2026, 1, 1)),
        ["SEC-002"] = new("SEC-002", "Encryption Standard", "2.0", new DateOnly(2025, 7, 1)),
        ["HIP-001"] = new("HIP-001", "HIPAA Business Associate Policy", "1.4", new DateOnly(2026, 3, 15))
    };

    public Task<PolicyVersion?> GetPolicyVersionAsync(string policyCode, CancellationToken ct) =>
        Task.FromResult(Policies.TryGetValue(policyCode?.Trim() ?? string.Empty, out var policy) ? policy : null);
}

public sealed class SampleServiceStatusService : IServiceStatusService
{
    private static readonly Dictionary<string, ServiceStatus> Statuses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["api"] = new("api", "Operational", "All regions healthy."),
        ["webhooks"] = new("webhooks", "Degraded", "Delivery delays of up to 5 minutes in us-east."),
        ["dashboard"] = new("dashboard", "Operational", "All regions healthy."),
        ["auth"] = new("auth", "Operational", "All regions healthy.")
    };

    public Task<ServiceStatus?> CheckServiceStatusAsync(string serviceName, CancellationToken ct) =>
        Task.FromResult(Statuses.TryGetValue(serviceName?.Trim() ?? string.Empty, out var status) ? status : null);
}

internal static class ToolResults
{
    public static string NotFound(string what, string value) =>
        string.Create(CultureInfo.InvariantCulture, $"No {what} found for '{value}'.");
}
