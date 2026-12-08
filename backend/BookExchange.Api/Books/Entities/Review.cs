using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Books.Entities;

public class Review
{
    public int Id { get; set; }

    public int BookCatalogId { get; set; }
    public BookCatalog? BookCatalog { get; set; }

    public required string UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public required decimal Rating { get; set; }
    public string? ReviewText { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
