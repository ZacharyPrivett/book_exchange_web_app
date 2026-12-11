namespace BookExchange.Api.Books.Dtos;

public record class LibraryEntryDto(
    int Id,
    int BookCatalogId,
    string Title,
    List<string> Authors,
    string? CoverImageUrl,
    string Status,
    bool OwnsCopy,
    DateTime CreatedAt,
    DateTime? UpdatedAt
);
