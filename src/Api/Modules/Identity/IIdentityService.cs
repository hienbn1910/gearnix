namespace Gearnix.Api.Modules.Identity;

/// <summary>What other parts of the application may ask Identity about users (Workflow.md §5.2).</summary>
public interface IIdentityService
{
    /// <summary>
    /// The full name of each given user id that belongs to an account, in one query. Ids without an account, such as
    /// the seed actor, are simply missing from the result.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> GetUserNamesAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
