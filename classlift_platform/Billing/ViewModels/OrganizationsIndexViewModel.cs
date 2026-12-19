using Billing.Models;

namespace Billing.ViewModels;

public class OrganizationsIndexViewModel
{
    public IReadOnlyList<Organization> Organizations { get; init; } = [];
    public IReadOnlyList<Organization> CancelledRegistrations { get; init; } = [];
    public IReadOnlyList<GracePeriodExpiredOrganizationViewModel> GracePeriodExpiredOrganizations { get; init; } = [];
    public IReadOnlyList<Organization> ExpiredPublicSignupOrganizations { get; init; } = [];
    public IReadOnlyList<Organization> UnverifiedPublicSignupOrganizations { get; init; } = [];
}

public sealed class GracePeriodExpiredOrganizationViewModel
{
    public int OrganizationId { get; init; }
    public string OrganizationName { get; init; } = string.Empty;
    public string? PlanName { get; init; }
    public DateTime GracePeriodEndDate { get; init; }
    public decimal OutstandingAmount { get; init; }
}
