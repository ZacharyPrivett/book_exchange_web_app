using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Books.Dtos;

// 0.0–10.0 scale, one decimal place (e.g. 5.1) — the database column rounds to a single
// decimal digit (decimal(3,1)), so any extra precision sent here is silently rounded on save.
public record class CreateReviewDto(
    [Range(typeof(decimal), "0.0", "10.0")] decimal Rating,
    string? ReviewText
);
