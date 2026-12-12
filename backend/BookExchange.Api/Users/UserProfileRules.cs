using BookExchange.Api.Data;
using BookExchange.Api.Users.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Users;

public static class UserProfileRules
{
    // Users with no privacy row get the defaults (everything visible).
    public static async Task<UserPrivacySettings> GetSettingsAsync(BookExchangeContext context, string userId) =>
        await context.UserPrivacySettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId)
        ?? new UserPrivacySettings { UserId = userId };

    // A block in either direction hides each user from the other.
    public static Task<bool> IsBlockedEitherWayAsync(BookExchangeContext context, string userA, string userB) =>
        context.UserBlocks.AnyAsync(b =>
            (b.BlockerId == userA && b.BlockedId == userB) ||
            (b.BlockerId == userB && b.BlockedId == userA));
}
