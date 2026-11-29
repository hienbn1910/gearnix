namespace Gearnix.Api.Modules.Catalog.Seeding;

/// <summary>A seeded top-level category and the names of its sub-categories, both in display order.</summary>
public sealed record SeedCategory(string Name, IReadOnlyList<string> Children);
