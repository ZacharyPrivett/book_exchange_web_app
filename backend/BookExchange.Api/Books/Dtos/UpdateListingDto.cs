namespace BookExchange.Api.Books.Dtos;

// DTO for updating a book listing's condition and notes. Status is intentionally absent —
// it's managed by the backend (trade lifecycle) or by DELETE /books/{id} (taking a listing down).
public record class UpdateListingDto(
    int? ConditionId,
    string? Notes
);
