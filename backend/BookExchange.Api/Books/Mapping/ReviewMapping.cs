using BookExchange.Api.Books.Dtos;
using BookExchange.Api.Books.Entities;

namespace BookExchange.Api.Books.Mapping;

public static class ReviewMapping
{
    // currentUserId is the caller's user ID (null for anonymous requests), used to compute
    // IsOwner — mirrors ListingMapping.ToDetailsDto's pattern.
    public static ReviewDto ToDto(this Review review, string? currentUserId = null) =>
        new(
            review.Id,
            review.BookCatalogId,
            review.Rating,
            review.ReviewText,
            review.UserId,
            review.User?.Profile?.DisplayName ?? review.User?.UserName ?? "Unknown",
            review.CreatedAt,
            review.UpdatedAt,
            currentUserId is not null && currentUserId == review.UserId);
}
