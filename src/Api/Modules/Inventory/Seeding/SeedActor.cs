namespace Gearnix.Api.Modules.Inventory.Seeding;

/// <summary>
/// The "user" recorded as the creator of seeded stock movements, so the ledger shows which stock came from seeding.
/// A fixed id, not an account: LoadTest seeds no Admin account.
/// </summary>
public static class SeedActor
{
    public static readonly Guid Id = Guid.Parse("00000000-5eed-7000-8000-000000000001");
}
