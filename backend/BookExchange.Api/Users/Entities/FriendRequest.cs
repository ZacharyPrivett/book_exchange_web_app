using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Users.Entities;

// A pending friend request. The row is deleted when it is accepted, declined, or cancelled.
public class FriendRequest
{
    public int Id { get; set; }

    public required string RequesterId { get; set; }
    public ApplicationUser? Requester { get; set; }

    public required string RecipientId { get; set; }
    public ApplicationUser? Recipient { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
