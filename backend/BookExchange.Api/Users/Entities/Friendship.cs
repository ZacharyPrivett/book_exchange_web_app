using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Users.Entities;

// A friendship is stored as two rows, one per direction, so "my friends" is a single-column lookup.
public class Friendship
{
    public required string UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public required string FriendId { get; set; }
    public ApplicationUser? Friend { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
