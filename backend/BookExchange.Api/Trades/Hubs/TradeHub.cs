using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Data;
using BookExchange.Api.Trades.Dtos;
using BookExchange.Api.Trades.Mapping;
using BookExchange.Api.Trades.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Trades.Hubs;

// Real-time chat for a trade. Clients join a per-trade group (for messages) and automatically
// join a per-user group on connect (for trade status updates sent by the REST endpoints).
[Authorize]
public class TradeHub(BookExchangeContext db) : Hub
{
    public static string TradeGroup(int tradeId) => $"trade-{tradeId}";
    public static string UserGroup(string userId) => $"user-{userId}";

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(Context.User!.GetUserId()));
        await base.OnConnectedAsync();
    }

    public async Task JoinTrade(int tradeId)
    {
        var userId = Context.User!.GetUserId();
        var isParticipant = await db.Trades.AnyAsync(t =>
            t.Id == tradeId && (t.RequesterId == userId || t.OwnerId == userId));
        if (!isParticipant)
        {
            throw new HubException("Trade not found.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, TradeGroup(tradeId));
    }

    public Task LeaveTrade(int tradeId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, TradeGroup(tradeId));

    public async Task SendMessage(int tradeId, string body)
    {
        var userId = Context.User!.GetUserId();
        body = (body ?? string.Empty).Trim();
        if (body.Length is 0 or > 2000)
        {
            throw new HubException("Messages must be 1-2000 characters.");
        }

        var trade = await db.Trades.FirstOrDefaultAsync(t =>
            t.Id == tradeId && (t.RequesterId == userId || t.OwnerId == userId));
        if (trade is null)
        {
            throw new HubException("Trade not found.");
        }

        // Chat is read-only once the trade is returned, declined, or cancelled.
        if (trade.Status is TradeStatus.Complete or TradeStatus.Declined or TradeStatus.Cancelled)
        {
            throw new HubException("This trade is read-only.");
        }

        var otherUserId = trade.RequesterId == userId ? trade.OwnerId : trade.RequesterId;
        var blocked = await db.UserBlocks.AnyAsync(b =>
            (b.BlockerId == userId && b.BlockedId == otherUserId) ||
            (b.BlockerId == otherUserId && b.BlockedId == userId));
        if (blocked)
        {
            throw new HubException("You can't message this user.");
        }

        var message = new TradeMessage
        {
            TradeId = tradeId,
            SenderId = userId,
            Body = body
        };
        db.TradeMessages.Add(message);
        await db.SaveChangesAsync();

        var senderName = await db.UserProfiles
            .Where(p => p.UserId == userId)
            .Select(p => p.DisplayName)
            .FirstOrDefaultAsync() ?? Context.User?.Identity?.Name ?? "Unknown";

        await Clients.Group(TradeGroup(tradeId)).SendAsync("ReceiveMessage", message.ToDto(senderName));
    }
}
