using System.ComponentModel.DataAnnotations;
using BookExchange.Api.Books.Entities;

namespace BookExchange.Api.Books.Dtos;

// Last-resort manual entry after a search came back empty; adds the book to the caller's
// library only — no listing, so no condition/notes.
public record class AddManualBookToLibraryDto(
    [Required] string Title,
    [Required] List<string> Authors,
    List<string>? Genres,
    string? Publisher,
    int? PublishedYear,
    int? PageCount,
    string? CoverImageUrl,
    string? Description,
    string? Isbn10,
    string? Isbn13,
    [EnumDataType(typeof(ShelfStatus))] ShelfStatus Status
);
