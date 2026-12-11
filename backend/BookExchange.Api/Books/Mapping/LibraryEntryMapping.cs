using BookExchange.Api.Books.Dtos;
using BookExchange.Api.Books.Entities;

namespace BookExchange.Api.Books.Mapping;

public static class LibraryEntryMapping
{
    public static LibraryEntryDto ToDto(this LibraryEntry entry) =>
        new(
            entry.Id,
            entry.BookCatalogId,
            entry.BookCatalog!.Title,
            entry.BookCatalog.Authors.Select(a => a.Name).ToList(),
            entry.BookCatalog.CoverImageUrl,
            entry.Status.ToString(),
            entry.OwnsCopy,
            entry.CreatedAt,
            entry.UpdatedAt);
}
