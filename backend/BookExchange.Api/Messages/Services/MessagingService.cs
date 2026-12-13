using BookExchange.Api.Data;
using BookExchange.Api.Messages.Entities;
using BookExchange.Api.Users;
using BookExchange.Api.Users.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Messages;

public interface IMessagingService
{
    // True when the sender may start or continue a direct message with the recipient.
    Task<bool> CanMessageAsync(string senderId, string recipientId);

    // Saves the message if the sender is allowed to message the recipient; returns null otherwise.
    Task<DirectMessage?> SendAsync(string senderId, string recipientId, string body);
}

public class MessagingService(
    BookExchangeContext context,
    IFriendService friendService,
    IUserPrivacyService privacyService) : IMessagingService
{
    public async Task<bool> CanMessageAsync(string senderId, string recipientId)
    {
        if (senderId == recipientId)
        {
            return false;
        }

        var recipientIsActive = await context.UserProfiles.AnyAsync(p => p.UserId == recipientId && p.User!.IsActive);
        if (!recipientIsActive)
        {
            return false;
        }

        if (await privacyService.IsBlockedEitherWayAsync(senderId, recipientId))
        {
            return false;
        }

        var settings = await privacyService.GetSettingsAsync(recipientId);
        return settings.MessagePermission switch
        {
            MessagePermission.Everyone => true,
            MessagePermission.Friends => await friendService.AreFriendsAsync(senderId, recipientId),
            _ => false
        };
    }

    public async Task<DirectMessage?> SendAsync(string senderId, string recipientId, string body)
    {
        if (!await CanMessageAsync(senderId, recipientId))
        {
            return null;
        }

        var message = new DirectMessage
        {
            SenderId = senderId,
            RecipientId = recipientId,
            Body = body
        };
        context.DirectMessages.Add(message);
        await context.SaveChangesAsync();

        return message;
    }
}
