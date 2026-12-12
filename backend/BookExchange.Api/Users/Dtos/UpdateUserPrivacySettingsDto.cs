using BookExchange.Api.Users.Entities;

namespace BookExchange.Api.Users.Dtos;

public record class UpdateUserPrivacySettingsDto(
    ProfileVisibility LibraryVisibility,
    ProfileVisibility ListingsVisibility,
    ProfileVisibility ReviewsVisibility,
    ProfileVisibility FriendsVisibility,
    MessagePermission MessagePermission
);
