using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Users.Entities;

// One row per user. A user with no row uses these defaults (see UserPrivacyService.GetSettingsAsync).
public class UserPrivacySettings
{
    public required string UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public ProfileVisibility LibraryVisibility { get; set; } = ProfileVisibility.Everyone;
    public ProfileVisibility ListingsVisibility { get; set; } = ProfileVisibility.Everyone;
    public ProfileVisibility ReviewsVisibility { get; set; } = ProfileVisibility.Everyone;
    public ProfileVisibility FriendsVisibility { get; set; } = ProfileVisibility.Everyone;
    public MessagePermission MessagePermission { get; set; } = MessagePermission.Friends;

    public DateTime? UpdatedAt { get; set; }
}
