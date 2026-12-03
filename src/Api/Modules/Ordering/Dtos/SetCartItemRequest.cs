namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>The quantity a cart line should have; it replaces the old one, so sending it twice changes nothing.</summary>
public sealed record SetCartItemRequest(int Quantity);
