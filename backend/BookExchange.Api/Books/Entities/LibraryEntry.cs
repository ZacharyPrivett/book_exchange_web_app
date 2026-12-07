using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Books.Entities;

// A user's personal bookshelf entry — independent of Listing (trading availability).
// Represents "I've read/own/want to read this book", regardless of whether the user
// currently has a physical copy listed for exchange.
public class LibraryEntry
{
    public int Id { get; set; }

    public int BookCatalogId { get; set; }
    public BookCatalog? BookCatalog { get; set; }

    public required string UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public ShelfStatus Status { get; set; } = ShelfStatus.Read;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
