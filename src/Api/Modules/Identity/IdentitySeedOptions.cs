namespace Gearnix.Api.Modules.Identity;

/// <summary>
/// Passwords of the demo staff, admin and customer accounts, from the "Seed" configuration section (user-secrets locally,
/// environment variables on the server). Never committed. Required only when seeding Development or Demo.
/// </summary>
public sealed class IdentitySeedOptions
{
    public const string SectionName = "Seed";

    public string? StaffPassword { get; set; }

    public string? AdminPassword { get; set; }

    /// <summary>Shared by both demo customers.</summary>
    public string? CustomerPassword { get; set; }
}
