namespace BookExchange.Api.Messages.Dtos;

public record class DirectMessageDto(
    int Id,
    string SenderId,
    string RecipientId,
    string Body,
    DateTime CreatedAt,
    DateTime? ReadAt
);

// One row per other user, newest conversation first.
public record class ConversationDto(
    string OtherUserId,
    string DisplayName,
    string? AvatarUrl,
    string LastMessage,
    DateTime LastMessageAt,
    int UnreadCount
);
