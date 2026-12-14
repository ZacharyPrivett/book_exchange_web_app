using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Data;
using BookExchange.Api.Messages;
using BookExchange.Api.Trades;
using BookExchange.Api.Trades.Endpoints;
using BookExchange.Api.Trades.Hubs;
using BookExchange.Api.Users.Dtos;
using BookExchange.Api.Users.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace BookExchange.Api.Users.Endpoints;

public static class UserEndpoints
{
    public static RouteGroupBuilder MapUserEndpoints(this WebApplication app)
    {
        var userGroup = app.MapGroup("users")
            .WithTags("User")
            .RequireAuthorization(); // All endpoints require authentications

        // Get current user profile
        userGroup.MapGet("me", GetCurrentUser)
            .WithName("GetCurrentUser")
            .Produces<UserProfileDto>(StatusCodes.Status200OK);

        // Update current user profile
        userGroup.MapPut("me", UpdateCurrentUser)
            .WithName("UpdateCurrentUser")
            .Produces<UserProfileDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);

        // Block a user: hides trade chat and stops new trades between the two users
        userGroup.MapPost("blocks/{userId}", BlockUser)
            .WithName("BlockUser")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest);

        userGroup.MapDelete("blocks/{userId}", UnblockUser)
            .WithName("UnblockUser")
            .Produces(StatusCodes.Status204NoContent);

        // Users the current user has blocked, so they can be unblocked from the profile page
        userGroup.MapGet("blocks", GetBlockedUsers)
            .WithName("GetBlockedUsers")
            .Produces<List<BlockedUserDto>>(StatusCodes.Status200OK);

        // Search active users by display name (excludes users blocked in either direction)
        userGroup.MapGet("search", SearchUsers)
            .WithName("SearchUsers")
            .Produces<List<UserSearchResultDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);

        // Public profile. Sections the owner has hidden come back as null.
        userGroup.MapGet("{userId}", GetUserProfile)
            .WithName("GetUserProfile")
            .Produces<PublicUserProfileDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        userGroup.MapGet("me/privacy", GetPrivacySettings)
            .WithName("GetPrivacySettings")
            .Produces<UserPrivacySettingsDto>(StatusCodes.Status200OK);

        userGroup.MapPut("me/privacy", UpdatePrivacySettings)
            .WithName("UpdatePrivacySettings")
            .Produces<UserPrivacySettingsDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);

        // Get all users (Admin only)
        userGroup.MapGet("", GetAllUsers)
            .RequireAuthorization("Admin")
            .WithName("GetAllUsers")
            .Produces<List<UserProfileDto>>(StatusCodes.Status200OK);

        // Delete current user's account (requires the current password)
        userGroup.MapDelete("me", DeleteCurrentUser)
            .WithName("DeleteCurrentUser")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest);

        // Delete user (Admin only)
        userGroup.MapDelete("{userId}", DeleteUser)
            .RequireAuthorization("Admin")
            .WithName("DeleteUser")
            .Produces(StatusCodes.Status204NoContent);
        
        return userGroup;
    }

    private static async Task<IResult> GetCurrentUser(
        ClaimsPrincipal claimsPrincipal,
        UserManager<ApplicationUser> userManager,
        BookExchangeContext context)
    {
        var userId = claimsPrincipal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (userId == null)
        {
            return Results.Unauthorized();
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return Results.NotFound();
        }

        var profile = await context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        if (profile == null)
        {
            return Results.NotFound(new { message = "User profile not found" });
        }

        var roles = await userManager.GetRolesAsync(user);

        var hasPassword = await userManager.HasPasswordAsync(user);
        var userDto = new UserProfileDto(
            user.Id,
            user.Email!,
            profile.FirstName,
            profile.LastName,
            profile.DisplayName,
            profile.PhoneNumber,
            profile.AvatarUrl,
            profile.Age,
            roles.ToList(),
            hasPassword
        );

        return Results.Ok(userDto);
    }

    private static async Task<IResult> UpdateCurrentUser(
        UpdateUserProfileDto dto,
        ClaimsPrincipal claimsPrincipal,
        UserManager<ApplicationUser> userManager,
        BookExchangeContext context)
    {
        var userId = claimsPrincipal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (userId == null)
        {
            return Results.Unauthorized();
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return Results.NotFound();
        }

        var profile = await context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        if (profile == null)
        {
            return Results.NotFound(new { message = "User profile not found" });
        }

        if (string.IsNullOrWhiteSpace(dto.FirstName) ||
            string.IsNullOrWhiteSpace(dto.LastName) ||
            string.IsNullOrWhiteSpace(dto.DisplayName))
        {
            return Results.BadRequest(new { message = "First name, last name, and display name are required" });
        }

        if (!string.IsNullOrWhiteSpace(dto.Age))
        {
            var ageError = UserProfileValidator.ValidateAdultAge(dto.Age);
            if (ageError != null)
            {
                return Results.BadRequest(new { message = ageError });
            }
        }

        var displayName = dto.DisplayName.Trim();

        // Display name must be unique across other users' profiles
        var displayNameTaken = await context.UserProfiles
            .AnyAsync(p => p.DisplayName == displayName && p.UserId != userId);
        if (displayNameTaken)
        {
            return Results.BadRequest(new { message = "Username is taken" });
        }

        profile.FirstName = dto.FirstName.Trim();
        profile.LastName = dto.LastName.Trim();
        profile.DisplayName = displayName;
        profile.PhoneNumber = dto.PhoneNumber;
        profile.AvatarUrl = dto.AvatarUrl;
        profile.Age = dto.Age;
        profile.UpdatedAt = DateTime.UtcNow;

        await context.SaveChangesAsync();

        var roles = await userManager.GetRolesAsync(user);

        var hasPassword = await userManager.HasPasswordAsync(user);
        return Results.Ok(new UserProfileDto(
            user.Id,
            user.Email!,
            profile.FirstName,
            profile.LastName,
            profile.DisplayName,
            profile.PhoneNumber,
            profile.AvatarUrl,
            profile.Age,
            roles.ToList(),
            hasPassword
        ));
    }

    private static async Task<IResult> BlockUser(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context,
        IFriendService friendService,
        IHubContext<TradeHub> hub)
    {
        var blockerId = claimsPrincipal.GetUserId();
        if (blockerId == userId)
        {
            return Results.BadRequest(new { message = "You can't block yourself" });
        }

        if (!await context.UserProfiles.AnyAsync(p => p.UserId == userId))
        {
            return Results.NotFound();
        }

        var alreadyBlocked = await context.UserBlocks
            .AnyAsync(b => b.BlockerId == blockerId && b.BlockedId == userId);
        if (!alreadyBlocked)
        {
            context.UserBlocks.Add(new UserBlock { BlockerId = blockerId, BlockedId = userId });
        }

        // A block ends the friendship, follows, and pending friend requests in both directions.
        await friendService.RemoveFriendshipAsync(blockerId, userId);
        await friendService.RemovePendingRequestsAsync(blockerId, userId);

        // Pending and not-yet-completed trades between the two users end now. Completed trades stay as records, with chat blocked.
        var closedRequests = await TradeRules.CancelUnfinishedTradesBetweenAsync(context, blockerId, userId);
        await context.SaveChangesAsync();

        foreach (var trade in closedRequests)
        {
            await TradesEndpoints.PublishAsync(trade, hub);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> UnblockUser(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var blockerId = claimsPrincipal.GetUserId();
        await context.UserBlocks
            .Where(b => b.BlockerId == blockerId && b.BlockedId == userId)
            .ExecuteDeleteAsync();

        return Results.NoContent();
    }

    private static async Task<IResult> GetBlockedUsers(
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var blockerId = claimsPrincipal.GetUserId();
        var blocked = await context.UserBlocks
            .Where(b => b.BlockerId == blockerId)
            .Join(context.UserProfiles, b => b.BlockedId, p => p.UserId, (b, p) => new BlockedUserDto(p.UserId, p.DisplayName))
            .ToListAsync();

        return Results.Ok(blocked);
    }

    private static async Task<IResult> SearchUsers(
        string? q,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var viewerId = claimsPrincipal.GetUserId();
        var term = q?.Trim() ?? string.Empty;
        if (term.Length < 2)
        {
            return Results.BadRequest(new { message = "Search must be at least 2 characters" });
        }

        var results = await context.UserProfiles.AsNoTracking()
            .Where(p => p.User!.IsActive && p.UserId != viewerId && p.DisplayName.Contains(term))
            .Where(p => !context.UserBlocks.Any(b =>
                (b.BlockerId == viewerId && b.BlockedId == p.UserId) ||
                (b.BlockerId == p.UserId && b.BlockedId == viewerId)))
            .OrderBy(p => p.DisplayName)
            .Take(20)
            .Select(p => new UserSearchResultDto(p.UserId, p.DisplayName, p.AvatarUrl))
            .ToListAsync();

        return Results.Ok(results);
    }

    private static async Task<IResult> GetUserProfile(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context,
        IFriendService friendService,
        IMessagingService messagingService,
        IUserPrivacyService privacyService,
        bool previewAsOthers = false)
    {
        var viewerId = claimsPrincipal.GetUserId();
        var isSelf = viewerId == userId;

        var profile = await context.UserProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId && p.User!.IsActive);
        if (profile is null)
        {
            return Results.NotFound();
        }

        // Blocked users get the same response as a missing user, so the block isn't revealed.
        if (!isSelf && await privacyService.IsBlockedEitherWayAsync(viewerId, userId))
        {
            return Results.NotFound();
        }

        var settings = await privacyService.GetSettingsAsync(userId);
        var isFriend = !isSelf && await friendService.AreFriendsAsync(viewerId, userId);
        // The owner sees everything unless they ask to preview the profile as other users see it.
        bool ownerBypass = isSelf && !previewAsOthers;
        bool CanSee(ProfileVisibility visibility) =>
            ownerBypass || visibility == ProfileVisibility.Everyone || (visibility == ProfileVisibility.Friends && isFriend);

        List<ProfileLibraryItemDto>? library = null;
        if (CanSee(settings.LibraryVisibility))
        {
            library = await context.LibraryEntries.AsNoTracking()
                .Where(e => e.UserId == userId)
                .OrderByDescending(e => e.UpdatedAt ?? e.CreatedAt)
                .Select(e => new ProfileLibraryItemDto(
                    e.BookCatalogId,
                    e.BookCatalog!.Title,
                    e.BookCatalog.Authors.Select(a => a.Name).ToList(),
                    e.BookCatalog.CoverImageUrl,
                    e.Status.ToString(),
                    e.OwnsCopy))
                .ToListAsync();
        }

        List<ProfileListingDto>? listings = null;
        if (CanSee(settings.ListingsVisibility))
        {
            listings = await context.Listings.AsNoTracking()
                .Where(l => l.OwnerId == userId && l.Status == ListingStatus.Available)
                .OrderByDescending(l => l.CreatedAt)
                .Select(l => new ProfileListingDto(
                    l.Id,
                    l.BookCatalogId,
                    l.BookCatalog!.Title,
                    l.BookCatalog.CoverImageUrl,
                    l.Condition!.Name,
                    l.CreatedAt))
                .ToListAsync();
        }

        List<ProfileReviewDto>? reviews = null;
        if (CanSee(settings.ReviewsVisibility))
        {
            reviews = await context.Reviews.AsNoTracking()
                .Where(r => r.UserId == userId)
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new ProfileReviewDto(
                    r.Id,
                    r.BookCatalogId,
                    r.BookCatalog!.Title,
                    r.BookCatalog.CoverImageUrl,
                    r.Rating,
                    r.ReviewText,
                    r.CreatedAt))
                .ToListAsync();
        }

        var relationship = isSelf
            ? new ProfileRelationshipDto(FriendStatus.None, null, false, false, false)
            : await GetRelationshipAsync(context, friendService, messagingService, viewerId, userId, isFriend);

        List<UserSearchResultDto>? mutualFriends = null;
        if (!isSelf && CanSee(settings.FriendsVisibility))
        {
            mutualFriends = await friendService.GetMutualFriendsAsync(viewerId, userId);
        }

        return Results.Ok(new PublicUserProfileDto(
            userId,
            profile.DisplayName,
            profile.Bio,
            profile.AvatarUrl,
            isSelf,
            library,
            listings,
            reviews,
            mutualFriends,
            relationship));
    }

    private static async Task<ProfileRelationshipDto> GetRelationshipAsync(
        BookExchangeContext context,
        IFriendService friendService,
        IMessagingService messagingService,
        string viewerId,
        string targetId,
        bool isFriend)
    {
        var outgoingRequestId = isFriend ? null : await context.FriendRequests.AsNoTracking()
            .Where(r => r.RequesterId == viewerId && r.RecipientId == targetId)
            .Select(r => (int?)r.Id)
            .FirstOrDefaultAsync();

        var incomingRequestId = isFriend || outgoingRequestId is not null ? null : await context.FriendRequests.AsNoTracking()
            .Where(r => r.RequesterId == targetId && r.RecipientId == viewerId)
            .Select(r => (int?)r.Id)
            .FirstOrDefaultAsync();

        var isFollowing = await context.UserFollows.AnyAsync(f => f.FollowerId == viewerId && f.FolloweeId == targetId);
        var followsYou = await context.UserFollows.AnyAsync(f => f.FollowerId == targetId && f.FolloweeId == viewerId);
        var canMessage = await messagingService.CanMessageAsync(viewerId, targetId);

        if (isFriend)
        {
            return new ProfileRelationshipDto(FriendStatus.Friends, null, isFollowing, followsYou, canMessage);
        }
        if (outgoingRequestId is not null)
        {
            return new ProfileRelationshipDto(FriendStatus.OutgoingRequest, outgoingRequestId, isFollowing, followsYou, canMessage);
        }
        if (incomingRequestId is not null)
        {
            return new ProfileRelationshipDto(FriendStatus.IncomingRequest, incomingRequestId, isFollowing, followsYou, canMessage);
        }

        return new ProfileRelationshipDto(FriendStatus.None, null, isFollowing, followsYou, canMessage);
    }

    private static async Task<IResult> GetPrivacySettings(
        ClaimsPrincipal claimsPrincipal,
        IUserPrivacyService privacyService)
    {
        var userId = claimsPrincipal.GetUserId();
        var settings = await privacyService.GetSettingsAsync(userId);

        return Results.Ok(new UserPrivacySettingsDto(
            settings.LibraryVisibility,
            settings.ListingsVisibility,
            settings.ReviewsVisibility,
            settings.FriendsVisibility,
            settings.MessagePermission));
    }

    private static async Task<IResult> UpdatePrivacySettings(
        UpdateUserPrivacySettingsDto dto,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        if (!Enum.IsDefined(dto.LibraryVisibility) ||
            !Enum.IsDefined(dto.ListingsVisibility) ||
            !Enum.IsDefined(dto.ReviewsVisibility) ||
            !Enum.IsDefined(dto.FriendsVisibility) ||
            !Enum.IsDefined(dto.MessagePermission))
        {
            return Results.BadRequest(new { message = "Invalid privacy value" });
        }

        var userId = claimsPrincipal.GetUserId();
        var settings = await context.UserPrivacySettings.FirstOrDefaultAsync(s => s.UserId == userId);
        if (settings is null)
        {
            settings = new UserPrivacySettings { UserId = userId };
            context.UserPrivacySettings.Add(settings);
        }

        settings.LibraryVisibility = dto.LibraryVisibility;
        settings.ListingsVisibility = dto.ListingsVisibility;
        settings.ReviewsVisibility = dto.ReviewsVisibility;
        settings.FriendsVisibility = dto.FriendsVisibility;
        settings.MessagePermission = dto.MessagePermission;
        settings.UpdatedAt = DateTime.UtcNow;

        await context.SaveChangesAsync();

        return Results.Ok(new UserPrivacySettingsDto(
            settings.LibraryVisibility,
            settings.ListingsVisibility,
            settings.ReviewsVisibility,
            settings.FriendsVisibility,
            settings.MessagePermission));
    }

    private static async Task<IResult> GetAllUsers(
        UserManager<ApplicationUser> userManager,
        BookExchangeContext context)
    {
        var users = userManager.Users.Where(u => u.IsActive).ToList();

        var userDtos = new List<UserProfileDto>();
        foreach (var user in users)
        {
            var profile = await context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);

            if (profile == null) continue; // Skips users without profiles

            var roles = await userManager.GetRolesAsync(user);
            var hasPassword = await userManager.HasPasswordAsync(user);
            userDtos.Add(new UserProfileDto(
                user.Id,
                user.Email!,
                profile.FirstName,
                profile.LastName,
                profile.DisplayName,
                profile.PhoneNumber,
                profile.AvatarUrl,
                profile.Age,
                roles.ToList(),
                hasPassword
            ));
        }

        return Results.Ok(userDtos);
    }

    private static async Task<IResult> DeleteCurrentUser(
        [FromBody] DeleteAccountDto dto,
        ClaimsPrincipal claimsPrincipal,
        UserManager<ApplicationUser> userManager,
        IAccountDeletionService accountDeletion)
    {
        var userId = claimsPrincipal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (userId == null)
        {
            return Results.Unauthorized();
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user == null || !user.IsActive)
        {
            return Results.NotFound();
        }

        // Confirm before deleting so a stolen access token alone can't delete the account.
        // Accounts with a password must re-enter it. Google/Microsoft-only accounts type DELETE instead.
        if (await userManager.HasPasswordAsync(user))
        {
            if (string.IsNullOrEmpty(dto.Password) || !await userManager.CheckPasswordAsync(user, dto.Password))
            {
                return Results.BadRequest(new { message = "Password is incorrect" });
            }
        }
        else if (dto.Confirmation != "DELETE")
        {
            return Results.BadRequest(new { message = "Type DELETE to confirm" });
        }

        await accountDeletion.DeleteAccountAsync(user);

        return Results.NoContent();
    }

    private static async Task<IResult> DeleteUser(
        string userId,
        UserManager<ApplicationUser> userManager,
        IAccountDeletionService accountDeletion)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return Results.NotFound();
        }    

        await accountDeletion.DeleteAccountAsync(user);

        return Results.NoContent();
    }

    
}
