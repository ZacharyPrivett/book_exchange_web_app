using BookExchange.Api.Users.Entities;

namespace BookExchange.Api.Users;

public interface IUserPrivacyService
{
    // Users with no privacy row get the defaults (everything visible).
    Task<UserPrivacySettings> GetSettingsAsync(string userId);

    // A block in either direction hides each user from the other.
    Task<bool> IsBlockedEitherWayAsync(string userA, string userB);
}
