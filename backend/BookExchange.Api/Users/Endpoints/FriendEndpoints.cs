using BookExchange.Api.Books.Entities;
using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Data;
using BookExchange.Api.Trades.Entities;
using BookExchange.Api.Users.Dtos;
using BookExchange.Api.Users.Entities;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace BookExchange.Api.Users.Endpoints;

public static class FriendEndpoints
{
    public static void MapFriendEndpoints(this WebApplication app)
    {
        var friendGroup = app.MapGroup("friends")
            .WithTags("Friends")
            .RequireAuthorization();

        friendGroup.MapGet("", GetFriends)
            .WithName("GetFriends")
            .Produces<List<UserSearchResultDto>>(StatusCodes.Status200OK);

        friendGroup.MapGet("activity", GetFriendActivity)
            .WithName("GetFriendActivity")
            .Produces<List<FriendActivityDto>>(StatusCodes.Status200OK);

        friendGroup.MapGet("requests", GetFriendRequests)
            .WithName("GetFriendRequests")
            .Produces<FriendRequestsDto>(StatusCodes.Status200OK);

        friendGroup.MapPost("requests/{userId}", SendFriendRequest)
            .WithName("SendFriendRequest")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        // Accept an incoming request (recipient only)
        friendGroup.MapPost("requests/{requestId:int}/accept", AcceptFriendRequest)
            .WithName("AcceptFriendRequest")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        // Decline an incoming request (recipient) or cancel an outgoing one (requester)
        friendGroup.MapDelete("requests/{requestId:int}", DeleteFriendRequest)
            .WithName("DeleteFriendRequest")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        friendGroup.MapDelete("{userId}", Unfriend)
            .WithName("Unfriend")
            .Produces(StatusCodes.Status204NoContent);

        var followGroup = app.MapGroup("follows")
            .WithTags("Follows")
            .RequireAuthorization();

        followGroup.MapGet("followers", GetFollowers)
            .WithName("GetFollowers")
            .Produces<List<UserSearchResultDto>>(StatusCodes.Status200OK);

        followGroup.MapGet("following", GetFollowing)
            .WithName("GetFollowing")
            .Produces<List<UserSearchResultDto>>(StatusCodes.Status200OK);

        followGroup.MapPut("{userId}", Follow)
            .WithName("Follow")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        followGroup.MapDelete("{userId}", Unfollow)
            .WithName("Unfollow")
            .Produces(StatusCodes.Status204NoContent);
    }

    private static async Task<IResult> GetFriends(
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var viewerId = claimsPrincipal.GetUserId();

        var friends = await context.UserProfiles.AsNoTracking()
            .Where(p => p.User!.IsActive && context.Friendships.Any(f => f.UserId == viewerId && f.FriendId == p.UserId))
            .OrderBy(p => p.DisplayName)
            .Select(p => new UserSearchResultDto(p.UserId, p.DisplayName, p.AvatarUrl))
            .ToListAsync();

        return Results.Ok(friends);
    }

    private const int ActivityPerTypeLimit = 50;

    private static async Task<IResult> GetFriendActivity(
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var viewerId = claimsPrincipal.GetUserId();
        var friendIds = context.Friendships.Where(f => f.UserId == viewerId).Select(f => f.FriendId);

        // A friend with no settings row uses the defaults (Everyone), so only hidden sections are listed here.
        var hiddenSettings = await context.UserPrivacySettings.AsNoTracking()
            .Where(s => friendIds.Contains(s.UserId) &&
                        (s.LibraryVisibility == ProfileVisibility.OnlyMe ||
                         s.ListingsVisibility == ProfileVisibility.OnlyMe ||
                         s.ReviewsVisibility == ProfileVisibility.OnlyMe))
            .Select(s => new { s.UserId, s.LibraryVisibility, s.ListingsVisibility, s.ReviewsVisibility })
            .ToListAsync();

        var hiddenListings = hiddenSettings.Where(s => s.ListingsVisibility == ProfileVisibility.OnlyMe).Select(s => s.UserId).ToList();
        var hiddenReviews = hiddenSettings.Where(s => s.ReviewsVisibility == ProfileVisibility.OnlyMe).Select(s => s.UserId).ToList();
        var hiddenLibrary = hiddenSettings.Where(s => s.LibraryVisibility == ProfileVisibility.OnlyMe).Select(s => s.UserId).ToList();

        var listings = await context.Listings.AsNoTracking()
            .Where(l => l.Status == ListingStatus.Available &&
                        friendIds.Contains(l.OwnerId) && !hiddenListings.Contains(l.OwnerId))
            .OrderByDescending(l => l.CreatedAt)
            .Take(ActivityPerTypeLimit)
            .Select(l => new
            {
                l.CreatedAt,
                UserId = l.OwnerId,
                DisplayName = l.Owner!.Profile!.DisplayName,
                l.Owner.Profile.AvatarUrl,
                l.BookCatalogId,
                BookTitle = l.BookCatalog!.Title,
                l.BookCatalog.CoverImageUrl,
                l.Notes
            })
            .ToListAsync();

        var reviews = await context.Reviews.AsNoTracking()
            .Where(r => friendIds.Contains(r.UserId) && !hiddenReviews.Contains(r.UserId))
            .OrderByDescending(r => r.CreatedAt)
            .Take(ActivityPerTypeLimit)
            .Select(r => new
            {
                r.CreatedAt,
                UserId = r.UserId,
                DisplayName = r.User!.Profile!.DisplayName,
                r.User.Profile.AvatarUrl,
                r.BookCatalogId,
                BookTitle = r.BookCatalog!.Title,
                r.BookCatalog.CoverImageUrl,
                r.ReviewText,
                r.Rating
            })
            .ToListAsync();

        var library = await context.LibraryEntries.AsNoTracking()
            .Where(e => friendIds.Contains(e.UserId) && !hiddenLibrary.Contains(e.UserId))
            .OrderByDescending(e => e.CreatedAt)
            .Take(ActivityPerTypeLimit)
            .Select(e => new
            {
                e.CreatedAt,
                UserId = e.UserId,
                DisplayName = e.User!.Profile!.DisplayName,
                e.User.Profile.AvatarUrl,
                e.BookCatalogId,
                BookTitle = e.BookCatalog!.Title,
                e.BookCatalog.CoverImageUrl,
                Status = e.Status
            })
            .ToListAsync();

        var friendIdSet = (await friendIds.ToListAsync()).ToHashSet();

        // Trades that completed the physical exchange. Each trade appears once, under the friend party
        // (the requester if both are friends). Only the friend's own name is shown.
        var trades = await context.Trades.AsNoTracking()
            .Where(t => (t.Status == TradeStatus.Exchanged || t.Status == TradeStatus.ReturnInProgress || t.Status == TradeStatus.Complete) &&
                        t.Items.Count > 0 &&
                        (friendIds.Contains(t.RequesterId) || friendIds.Contains(t.OwnerId)))
            .OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt)
            .Take(ActivityPerTypeLimit)
            .Select(t => new
            {
                OccurredAt = t.UpdatedAt ?? t.CreatedAt,
                t.RequesterId,
                RequesterName = t.Requester!.Profile!.DisplayName,
                RequesterAvatar = t.Requester.Profile.AvatarUrl,
                t.OwnerId,
                OwnerName = t.Owner!.Profile!.DisplayName,
                OwnerAvatar = t.Owner.Profile.AvatarUrl,
                BookCount = t.Items.Count,
                Items = t.Items.Select(i => new
                {
                    i.Side,
                    i.Listing!.BookCatalogId,
                    BookTitle = i.Listing.BookCatalog!.Title,
                    i.Listing.BookCatalog.CoverImageUrl
                }).ToList()
            })
            .ToListAsync();

        var tradeActivity = trades
            .Select(t =>
            {
                var actorIsRequester = friendIdSet.Contains(t.RequesterId);
                var actorId = actorIsRequester ? t.RequesterId : t.OwnerId;
                if (hiddenListings.Contains(actorId))
                {
                    return null;
                }

                // The requester receives the Requested side; the owner receives the Offered side.
                var receivedSide = actorIsRequester ? TradeItemSide.Requested : TradeItemSide.Offered;
                var received = t.Items.FirstOrDefault(i => i.Side == receivedSide) ?? t.Items[0];

                return new FriendActivityDto(FriendActivityType.Trade, t.OccurredAt, actorId,
                    actorIsRequester ? t.RequesterName : t.OwnerName,
                    actorIsRequester ? t.RequesterAvatar : t.OwnerAvatar,
                    received.BookCatalogId, received.BookTitle, received.CoverImageUrl,
                    $"Exchanged {t.BookCount} book{(t.BookCount == 1 ? "" : "s")}", null);
            })
            .OfType<FriendActivityDto>();

        var activity = listings
            .Select(l => new FriendActivityDto(FriendActivityType.Listing, l.CreatedAt, l.UserId, l.DisplayName,
                l.AvatarUrl, l.BookCatalogId, l.BookTitle, l.CoverImageUrl, l.Notes, null))
            .Concat(reviews.Select(r => new FriendActivityDto(FriendActivityType.Review, r.CreatedAt, r.UserId,
                r.DisplayName, r.AvatarUrl, r.BookCatalogId, r.BookTitle, r.CoverImageUrl, r.ReviewText, r.Rating)))
            .Concat(library.Select(e => new FriendActivityDto(FriendActivityType.Library, e.CreatedAt, e.UserId,
                e.DisplayName, e.AvatarUrl, e.BookCatalogId, e.BookTitle, e.CoverImageUrl, e.Status.ToString(), null)))
            .Concat(tradeActivity)
            .OrderByDescending(a => a.OccurredAt)
            .Take(ActivityPerTypeLimit)
            .ToList();

        return Results.Ok(activity);
    }

    private static async Task<IResult> GetFriendRequests(
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var userId = claimsPrincipal.GetUserId();

        var incoming = await context.FriendRequests.AsNoTracking()
            .Where(r => r.RecipientId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new FriendRequestDto(
                r.Id,
                r.RequesterId,
                r.Requester!.Profile!.DisplayName,
                r.Requester.Profile.AvatarUrl,
                r.CreatedAt))
            .ToListAsync();

        var outgoing = await context.FriendRequests.AsNoTracking()
            .Where(r => r.RequesterId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new FriendRequestDto(
                r.Id,
                r.RecipientId,
                r.Recipient!.Profile!.DisplayName,
                r.Recipient.Profile.AvatarUrl,
                r.CreatedAt))
            .ToListAsync();

        return Results.Ok(new FriendRequestsDto(incoming, outgoing));
    }

    private static async Task<IResult> SendFriendRequest(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context,
        IFriendService friendService,
        IUserPrivacyService privacyService)
    {
        var requesterId = claimsPrincipal.GetUserId();
        if (requesterId == userId)
        {
            return Results.BadRequest(new { message = "You can't send a friend request to yourself" });
        }

        if (!await context.UserProfiles.AnyAsync(p => p.UserId == userId && p.User!.IsActive))
        {
            return Results.NotFound();
        }

        // Blocked in either direction looks like a missing user, same as the profile endpoint.
        if (await privacyService.IsBlockedEitherWayAsync(requesterId, userId))
        {
            return Results.NotFound();
        }

        if (await friendService.AreFriendsAsync(requesterId, userId))
        {
            return Results.Conflict(new { message = "You are already friends" });
        }

        var pendingBetween = await context.FriendRequests.AnyAsync(r =>
            (r.RequesterId == requesterId && r.RecipientId == userId) ||
            (r.RequesterId == userId && r.RecipientId == requesterId));
        if (pendingBetween)
        {
            return Results.Conflict(new { message = "A friend request is already pending" });
        }

        context.FriendRequests.Add(new FriendRequest { RequesterId = requesterId, RecipientId = userId });
        await context.SaveChangesAsync();

        return Results.NoContent();
    }

    private static async Task<IResult> AcceptFriendRequest(
        int requestId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context,
        IFriendService friendService,
        IUserPrivacyService privacyService)
    {
        var userId = claimsPrincipal.GetUserId();
        var request = await context.FriendRequests
            .FirstOrDefaultAsync(r => r.Id == requestId && r.RecipientId == userId);
        if (request is null)
        {
            return Results.NotFound();
        }

        if (await privacyService.IsBlockedEitherWayAsync(request.RequesterId, userId))
        {
            return Results.NotFound();
        }

        context.FriendRequests.Remove(request);
        if (!await friendService.AreFriendsAsync(request.RequesterId, userId))
        {
            await friendService.AddFriendshipAsync(request.RequesterId, userId);
        }

        await context.SaveChangesAsync();

        return Results.NoContent();
    }

    private static async Task<IResult> DeleteFriendRequest(
        int requestId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var userId = claimsPrincipal.GetUserId();
        var request = await context.FriendRequests
            .FirstOrDefaultAsync(r => r.Id == requestId && (r.RequesterId == userId || r.RecipientId == userId));
        if (request is null)
        {
            return Results.NotFound();
        }

        context.FriendRequests.Remove(request);
        await context.SaveChangesAsync();

        return Results.NoContent();
    }

    private static async Task<IResult> Unfriend(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context,
        IFriendService friendService)
    {
        var viewerId = claimsPrincipal.GetUserId();

        await friendService.RemoveFriendshipAsync(viewerId, userId);
        await context.SaveChangesAsync();

        return Results.NoContent();
    }

    private static async Task<IResult> GetFollowers(
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var viewerId = claimsPrincipal.GetUserId();

        var followers = await context.UserProfiles.AsNoTracking()
            .Where(p => p.User!.IsActive &&
                        context.UserFollows.Any(f => f.FollowerId == p.UserId && f.FolloweeId == viewerId) &&
                        !context.UserBlocks.Any(b =>
                            (b.BlockerId == viewerId && b.BlockedId == p.UserId) ||
                            (b.BlockerId == p.UserId && b.BlockedId == viewerId)))
            .OrderBy(p => p.DisplayName)
            .Select(p => new UserSearchResultDto(p.UserId, p.DisplayName, p.AvatarUrl))
            .ToListAsync();

        return Results.Ok(followers);
    }

    private static async Task<IResult> GetFollowing(
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var viewerId = claimsPrincipal.GetUserId();

        var following = await context.UserProfiles.AsNoTracking()
            .Where(p => p.User!.IsActive &&
                        context.UserFollows.Any(f => f.FollowerId == viewerId && f.FolloweeId == p.UserId) &&
                        !context.UserBlocks.Any(b =>
                            (b.BlockerId == viewerId && b.BlockedId == p.UserId) ||
                            (b.BlockerId == p.UserId && b.BlockedId == viewerId)))
            .OrderBy(p => p.DisplayName)
            .Select(p => new UserSearchResultDto(p.UserId, p.DisplayName, p.AvatarUrl))
            .ToListAsync();

        return Results.Ok(following);
    }

    private static async Task<IResult> Follow(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context,
        IUserPrivacyService privacyService)
    {
        var followerId = claimsPrincipal.GetUserId();
        if (followerId == userId)
        {
            return Results.BadRequest(new { message = "You can't follow yourself" });
        }

        if (!await context.UserProfiles.AnyAsync(p => p.UserId == userId && p.User!.IsActive))
        {
            return Results.NotFound();
        }

        if (await privacyService.IsBlockedEitherWayAsync(followerId, userId))
        {
            return Results.NotFound();
        }

        var alreadyFollowing = await context.UserFollows
            .AnyAsync(f => f.FollowerId == followerId && f.FolloweeId == userId);
        if (!alreadyFollowing)
        {
            context.UserFollows.Add(new UserFollow { FollowerId = followerId, FolloweeId = userId });
            await context.SaveChangesAsync();
        }

        return Results.NoContent();
    }

    private static async Task<IResult> Unfollow(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var followerId = claimsPrincipal.GetUserId();
        await context.UserFollows
            .Where(f => f.FollowerId == followerId && f.FolloweeId == userId)
            .ExecuteDeleteAsync();

        return Results.NoContent();
    }
}
