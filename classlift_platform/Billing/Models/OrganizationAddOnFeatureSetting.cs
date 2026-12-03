namespace Billing.Models;

/// <summary>
/// Platform-owned entitlement projection for a Feature granted by an Add-on.
/// Organization administrators must not edit this record directly.
/// </summary>
public class OrganizationAddOnFeatureSetting
{
    public int OrganizationAddOnFeatureSettingId { get; set; }
    public int OrganizationId { get; set; }
    public int FeatureId { get; set; }
    public bool IsEnabled { get; set; }
    public DateTime UpdatedAt { get; set; }

    public virtual Organization Organization { get; set; } = null!;
    public virtual Feature Feature { get; set; } = null!;
}
