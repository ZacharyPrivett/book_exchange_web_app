using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Messages.Dtos;
using BookExchange.Api.Messages.Mapping;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace BookExchange.Api.Messages.Hubs;

// Real-time direct messages. Each connection joins a per-user group so new messages reach every open tab.
[Authorize]
public class DirectMessageHub(IMessagingService messagingService) : Hub
{
    public static string UserGroup(string userId) => $"dm-{userId}";

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(Context.User!.GetUserId()));
        await base.OnConnectedAsync();
    }

    public async Task SendMessage(string recipientId, string body)
    {
        var senderId = Context.User!.GetUserId();
        body = (body ?? string.Empty).Trim();
        if (body.Length is 0 or > 2000)
        {
            throw new HubException("Messages must be 1-2000 characters.");
        }

        var message = await messagingService.SendAsync(senderId, recipientId, body);
        if (message is null)
        {
            throw new HubException("You can't message this user.");
        }

        var dto = message.ToDto();
        await Clients.Groups(new[] { UserGroup(recipientId), UserGroup(senderId) })
            .SendAsync("ReceiveDirectMessage", dto);
    }
}
