using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Data;
using BookExchange.Api.Messages.Entities;
using BookExchange.Api.Trades;
using BookExchange.Api.Trades.Entities;
using BookExchange.Api.Users.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Users;

// Erases a user's personal data and social connections. The login row is kept but disabled, and completed
// trades and reports stay so the other party's record and any safety report remain intact.
public static class AccountDeletion
{
    public const string AccountDeletedReason = "This trade was cancelled because a member deleted their account.";

    public static async Task DeleteAccountAsync(
        BookExchangeContext db,
        UserManager<ApplicationUser> userManager,
        ApplicationUser user)
    {
        var userId = user.Id;
        var now = DateTime.UtcNow;

        // Unfinished trades can't go through once the account is gone. Accepted trades hand their books back first.
        var openTrades = await db.Trades
            .Include(t => t.Items).ThenInclude(i => i.Listing)
            .Where(t => (t.Status == TradeStatus.Requested || t.Status == TradeStatus.Accepted) &&
                        (t.RequesterId == userId || t.OwnerId == userId))
            .ToListAsync();

        foreach (var trade in openTrades)
        {
            if (trade.Status == TradeStatus.Accepted)
            {
                TradeRules.ReleaseBooks(trade);
            }

            trade.Status = TradeStatus.Cancelled;
            trade.ClosedReason = AccountDeletedReason;
            trade.UpdatedAt = now;
        }

        // Books the user still owns are taken off the market.
        var listings = await db.Listings
            .Where(l => l.OwnerId == userId &&
                        (l.Status == ListingStatus.Available || l.Status == ListingStatus.Private || l.Status == ListingStatus.InTrade))
            .ToListAsync();
        foreach (var listing in listings)
        {
            listing.Status = ListingStatus.Removed;
            listing.UpdatedAt = now;
        }

        db.LibraryEntries.RemoveRange(await db.LibraryEntries.Where(e => e.UserId == userId).ToListAsync());
        db.Reviews.RemoveRange(await db.Reviews.Where(r => r.UserId == userId).ToListAsync());
        db.UserPrivacySettings.RemoveRange(await db.UserPrivacySettings.Where(s => s.UserId == userId).ToListAsync());
        db.Friendships.RemoveRange(await db.Friendships.Where(f => f.UserId == userId || f.FriendId == userId).ToListAsync());
        db.UserFollows.RemoveRange(await db.UserFollows.Where(f => f.FollowerId == userId || f.FolloweeId == userId).ToListAsync());
        db.FriendRequests.RemoveRange(await db.FriendRequests.Where(r => r.RequesterId == userId || r.RecipientId == userId).ToListAsync());
        db.UserBlocks.RemoveRange(await db.UserBlocks.Where(b => b.BlockerId == userId || b.BlockedId == userId).ToListAsync());
        db.DirectMessages.RemoveRange(await db.DirectMessages.Where(m => m.SenderId == userId || m.RecipientId == userId).ToListAsync());
        db.RefreshToken.RemoveRange(await db.RefreshToken.Where(t => t.UserId == userId).ToListAsync());

        // Scrub the profile. The display name must stay unique, so it gets a random placeholder.
        var profile = await db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        if (profile != null)
        {
            profile.FirstName = "Deleted";
            profile.LastName = "User";
            profile.DisplayName = "deleted-" + Guid.NewGuid().ToString("N")[..12];
            profile.Bio = null;
            profile.AvatarUrl = null;
            profile.Age = null;
            profile.DateOfBirth = null;
            profile.PhoneNumber = null;
            profile.UpdatedAt = now;
        }

        // Remove sign-in methods so the account can't be used again.
        foreach (var login in await userManager.GetLoginsAsync(user))
        {
            await userManager.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey);
        }
        await userManager.RemovePasswordAsync(user);
        await userManager.SetEmailAsync(user, null);
        await userManager.SetUserNameAsync(user, $"deleted-{userId}");
        await userManager.UpdateSecurityStampAsync(user);

        user.IsActive = false;
        user.DeletedAt = now;
        await userManager.UpdateAsync(user);

        await db.SaveChangesAsync();
    }
}
