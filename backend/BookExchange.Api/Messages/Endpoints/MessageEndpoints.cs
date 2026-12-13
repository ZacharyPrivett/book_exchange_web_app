using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Data;
using BookExchange.Api.Messages.Dtos;
using BookExchange.Api.Messages.Mapping;
using BookExchange.Api.Users;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace BookExchange.Api.Messages.Endpoints;

public static class MessageEndpoints
{
    // How many recent messages are scanned when building the conversation list.
    private const int ConversationScanLimit = 500;
    private const int HistoryPageSize = 50;

    public static void MapMessageEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("messages")
            .WithTags("Messages")
            .RequireAuthorization();

        group.MapGet("conversations", GetConversations)
            .WithName("GetConversations")
            .Produces<List<ConversationDto>>(StatusCodes.Status200OK);

        group.MapGet("{userId}", GetHistory)
            .WithName("GetMessageHistory")
            .Produces<List<DirectMessageDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("{userId}/read", MarkRead)
            .WithName("MarkMessagesRead")
            .Produces(StatusCodes.Status204NoContent);
    }

    private static async Task<IResult> GetConversations(ClaimsPrincipal claimsPrincipal, BookExchangeContext context)
    {
        var viewerId = claimsPrincipal.GetUserId();

        var blockedIds = await context.UserBlocks.AsNoTracking()
            .Where(b => b.BlockerId == viewerId || b.BlockedId == viewerId)
            .Select(b => b.BlockerId == viewerId ? b.BlockedId : b.BlockerId)
            .ToListAsync();

        var recent = await context.DirectMessages.AsNoTracking()
            .Where(m => m.SenderId == viewerId || m.RecipientId == viewerId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(ConversationScanLimit)
            .ToListAsync();

        // Newest message per other user, skipping blocked users.
        var latest = recent
            .GroupBy(m => m.SenderId == viewerId ? m.RecipientId : m.SenderId)
            .Where(g => !blockedIds.Contains(g.Key))
            .Select(g => new { OtherUserId = g.Key, Last = g.First() })
            .ToList();

        var unreadBySender = await context.DirectMessages.AsNoTracking()
            .Where(m => m.RecipientId == viewerId && m.ReadAt == null)
            .GroupBy(m => m.SenderId)
            .Select(g => new { SenderId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SenderId, x => x.Count);

        var otherIds = latest.Select(c => c.OtherUserId).ToList();
        var profiles = await context.UserProfiles.AsNoTracking()
            .Where(p => otherIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId);

        var conversations = latest
            .Where(c => profiles.ContainsKey(c.OtherUserId))
            .Select(c => new ConversationDto(
                c.OtherUserId,
                profiles[c.OtherUserId].DisplayName,
                profiles[c.OtherUserId].AvatarUrl,
                c.Last.Body,
                c.Last.CreatedAt,
                unreadBySender.GetValueOrDefault(c.OtherUserId)))
            .OrderByDescending(c => c.LastMessageAt)
            .ToList();

        return Results.Ok(conversations);
    }

    private static async Task<IResult> GetHistory(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context,
        IUserPrivacyService privacyService)
    {
        var viewerId = claimsPrincipal.GetUserId();

        // Blocked users get the same response as a missing conversation.
        if (await privacyService.IsBlockedEitherWayAsync(viewerId, userId))
        {
            return Results.NotFound();
        }

        // Newest page is fetched, then returned oldest-first for display.
        var page = await context.DirectMessages.AsNoTracking()
            .Where(m => (m.SenderId == viewerId && m.RecipientId == userId) ||
                        (m.SenderId == userId && m.RecipientId == viewerId))
            .OrderByDescending(m => m.CreatedAt)
            .Take(HistoryPageSize)
            .Select(m => new DirectMessageDto(m.Id, m.SenderId, m.RecipientId, m.Body, m.CreatedAt, m.ReadAt))
            .ToListAsync();
        page.Reverse();

        return Results.Ok(page);
    }

    private static async Task<IResult> MarkRead(
        string userId,
        ClaimsPrincipal claimsPrincipal,
        BookExchangeContext context)
    {
        var viewerId = claimsPrincipal.GetUserId();

        await context.DirectMessages
            .Where(m => m.SenderId == userId && m.RecipientId == viewerId && m.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ReadAt, DateTime.UtcNow));

        return Results.NoContent();
    }
}
