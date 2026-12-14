using BookExchange.Api.Data;
using BookExchange.Api.Users.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Users;

public class UserPrivacyService(BookExchangeContext context) : IUserPrivacyService
{
    public async Task<UserPrivacySettings> GetSettingsAsync(string userId) =>
        await context.UserPrivacySettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId)
        ?? new UserPrivacySettings { UserId = userId };

    public Task<bool> IsBlockedEitherWayAsync(string userA, string userB) =>
        context.UserBlocks.AnyAsync(b =>
            (b.BlockerId == userA && b.BlockedId == userB) ||
            (b.BlockerId == userB && b.BlockedId == userA));
}
