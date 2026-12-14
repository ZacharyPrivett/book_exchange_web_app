namespace BookExchange.Api.Users.Dtos;

public enum FriendActivityType
{
    Listing,
    Review,
    Library,
    Trade
}

// Detail is the listing notes, the review text, the shelf status, or the trade size, depending on Type.
// For Trade, BookTitle is the book the friend received and UserId is the friend (the other party is not named).
public record class FriendActivityDto(
    FriendActivityType Type,
    DateTime OccurredAt,
    string UserId,
    string DisplayName,
    string? AvatarUrl,
    int BookCatalogId,
    string BookTitle,
    string? CoverImageUrl,
    string? Detail,
    decimal? Rating);
