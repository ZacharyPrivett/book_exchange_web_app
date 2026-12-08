using System.ComponentModel.DataAnnotations;
using BookExchange.Api.Books.Entities;

namespace BookExchange.Api.Books.Dtos;

// Adds a search result to the caller's library without listing it for trade. Provide exactly
// one of CatalogId (Local/Manual results) or GoogleBooksId (a Google Books result not cached yet).
public record class AddBookToLibraryDto(
    int? CatalogId,
    string? GoogleBooksId,
    [EnumDataType(typeof(ShelfStatus))] ShelfStatus Status
);
