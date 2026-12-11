using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Users.Entities;

public class UserBlock
{
    public required string BlockerId { get; set; }
    public ApplicationUser? Blocker { get; set; }

    public required string BlockedId { get; set; }
    public ApplicationUser? Blocked { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
