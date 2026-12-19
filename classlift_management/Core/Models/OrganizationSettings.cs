namespace Core.Models;

public sealed class OrganizationSettings
{
    public int OrganizationSettingsId { get; set; } = 1;
    public string OrganizationType { get; set; } = "Coaching";
    public string ProviderSingular { get; set; } = "Coach";
    public string ProviderPlural { get; set; } = "Coaches";
    public string ParticipantSingular { get; set; } = "Child";
    public string ParticipantPlural { get; set; } = "Children";
    public bool ParticipantsRequireParentSupport { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
