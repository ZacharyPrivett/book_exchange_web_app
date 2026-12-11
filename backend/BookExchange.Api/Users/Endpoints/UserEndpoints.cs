using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Data;
using BookExchange.Api.Trades;
using BookExchange.Api.Trades.Endpoints;
using BookExchange.Api.Trades.Hubs;
using BookExchange.Api.Users.Dtos;
using BookExchange.Api.Users.Entities;
using Microsoft.AspNetCore.Identity;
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

        // Get all users (Admin only)
        userGroup.Map("", GetAllUsers)
            .RequireAuthorization("Admin")
            .WithName("GetAllUsers")
            .Produces<List<UserProfileDto>>(StatusCodes.Status200OK);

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

        var userDto = new UserProfileDto(
            user.Id,
            user.Email!,
            profile.FirstName,
            profile.LastName,
            profile.DisplayName,
            profile.PhoneNumber,
            profile.AvatarUrl,
            profile.Age,
            roles.ToList()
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

        return Results.Ok(new UserProfileDto(
            user.Id,
            user.Email!,
            profile.FirstName,
            profile.LastName,
            profile.DisplayName,
            profile.PhoneNumber,
            profile.AvatarUrl,
            profile.Age,
            roles.ToList()
        ));
    }

    private static async Task<IResult> BlockUser(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context,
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
            userDtos.Add(new UserProfileDto(
                user.Id,
                user.Email!,
                profile.FirstName,
                profile.LastName,
                profile.DisplayName,
                profile.PhoneNumber,
                profile.AvatarUrl,
                profile.Age,
                roles.ToList()
            ));
        }

        return Results.Ok(userDtos);
    }

    private static async Task<IResult> DeleteUser(
        string userId,
        UserManager<ApplicationUser> userManager)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return Results.NotFound();
        }    

        user.IsActive = false;
        user.DeletedAt = DateTime.UtcNow;
        await userManager.UpdateAsync(user);

        return Results.NoContent();
    }
    
}
