using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Books.Dtos;

// PATCH-style partial update, mirroring UpdateListingDto: null means "leave unchanged".
// Rating is 0.0–10.0, one decimal place — see CreateReviewDto.
public record class UpdateReviewDto(
    [Range(typeof(decimal), "0.0", "10.0")] decimal? Rating,
    string? ReviewText
);
