namespace BookExchange.Api.Books.Dtos;

public record class ReviewDto(
    int Id,
    int BookCatalogId,
    decimal Rating,
    string? ReviewText,
    string ReviewerId,
    string ReviewerDisplayName,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    bool IsOwner
);
