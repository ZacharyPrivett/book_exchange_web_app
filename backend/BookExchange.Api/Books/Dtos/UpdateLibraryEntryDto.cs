using System.ComponentModel.DataAnnotations;
using BookExchange.Api.Books.Entities;

namespace BookExchange.Api.Books.Dtos;

// Partial update of a bookshelf entry. Null fields are left unchanged.
public record class UpdateLibraryEntryDto(
    [EnumDataType(typeof(ShelfStatus))] ShelfStatus? Status,
    bool? OwnsCopy
);
