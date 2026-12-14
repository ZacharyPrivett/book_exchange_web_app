namespace BookExchange.Api.Books.Dtos;

// One Available listing of a book, as shown on that book's page.
public record class BookListingDto(
    int Id,
    string ConditionName,
    string? Notes,
    string OwnerId,
    string OwnerDisplayName,
    DateTime CreatedAt,
    bool IsOwner
);
