namespace BookExchange.Api.Books.Dtos;

// A book (BookCatalog) as shown on its own page: the book's data, its community rating,
// the caller's shelf status for it, and the copies currently up for trade.
// AverageRating is null when nobody has reviewed the book yet; MyShelfStatus is null when
// the caller is anonymous or hasn't added it to their library.
public record class BookDetailsDto(
    int CatalogId,
    string Title,
    List<string> Authors,
    List<string> Genres,
    string? Publisher,
    int? PublishedYear,
    int? PageCount,
    string? CoverImageUrl,
    string? Description,
    decimal? AverageRating,
    int ReviewCount,
    string? MyShelfStatus,
    List<BookListingDto> Listings
);
