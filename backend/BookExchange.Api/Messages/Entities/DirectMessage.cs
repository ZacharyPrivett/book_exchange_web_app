using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Messages.Entities;

// A direct message between two users. Stored one row per message; history is read by user pair.
public class DirectMessage
{
    public int Id { get; set; }

    public required string SenderId { get; set; }
    public ApplicationUser? Sender { get; set; }

    public required string RecipientId { get; set; }
    public ApplicationUser? Recipient { get; set; }

    public required string Body { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Null until the recipient opens the conversation.
    public DateTime? ReadAt { get; set; }
}
