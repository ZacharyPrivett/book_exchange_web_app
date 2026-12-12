using BookExchange.Api.Messages.Dtos;
using BookExchange.Api.Messages.Entities;

namespace BookExchange.Api.Messages.Mapping;

public static class DirectMessageMapping
{
    public static DirectMessageDto ToDto(this DirectMessage message) =>
        new(message.Id, message.SenderId, message.RecipientId, message.Body, message.CreatedAt, message.ReadAt);
}
