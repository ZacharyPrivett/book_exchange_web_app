using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Users.Entities;

// One-way follow. Follows don't need approval. Friends follow each other automatically.
public class UserFollow
{
    public required string FollowerId { get; set; }
    public ApplicationUser? Follower { get; set; }

    public required string FolloweeId { get; set; }
    public ApplicationUser? Followee { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
