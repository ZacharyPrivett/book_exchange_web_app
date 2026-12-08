using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Books.Dtos;

// Lists a book from the caller's library for trade/giveaway. The book must already be in
// the caller's library (see AddBookToLibraryDto / AddManualBookToLibraryDto).
public record class CreateListingDto(
    [Required] int CatalogId,
    [Required] int ConditionId,
    string? Notes
);
