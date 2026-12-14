namespace BookExchange.Api.Users.Dtos;

// Another user's profile as seen by the caller. A section is null when the owner has hidden it from the caller.
public record class PublicUserProfileDto(
    string UserId,
    string DisplayName,
    string? Bio,
    string? AvatarUrl,
    bool IsSelf,
    List<ProfileLibraryItemDto>? Library,
    List<ProfileListingDto>? Listings,
    List<ProfileReviewDto>? Reviews,
    // Null when the owner hides their friends list from the viewer (or on the owner's own profile).
    List<UserSearchResultDto>? MutualFriends,
    ProfileRelationshipDto Relationship
);

public record class ProfileLibraryItemDto(
    int BookCatalogId,
    string Title,
    List<string> Authors,
    string? CoverImageUrl,
    string Status,
    bool OwnsCopy
);

public record class ProfileListingDto(
    int Id,
    int BookCatalogId,
    string Title,
    string? CoverImageUrl,
    string ConditionName,
    DateTime CreatedAt
);

public record class ProfileReviewDto(
    int Id,
    int BookCatalogId,
    string Title,
    string? CoverImageUrl,
    decimal Rating,
    string? ReviewText,
    DateTime CreatedAt
);
