using BookExchange.Api.Books.Dtos;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Books.Services;

// Finds or creates BookCatalog rows for the library endpoints. None of these methods save —
// new rows are added to the context and the caller's SaveChangesAsync persists them.
public static class BookCatalogResolver
{
    // Resolves a search result to a catalog row: by CatalogId (Local/Manual results), or by
    // GoogleBooksId — reusing the cached row if there is one, otherwise fetching and caching
    // the volume from Google Books. Returns null when the book can't be found.
    public static async Task<BookCatalog?> ResolveAsync(
        int? catalogId,
        string? googleBooksId,
        IGoogleBooksService googleBooks,
        BookExchangeContext dbContext)
    {
        if (catalogId is not null)
        {
            return await dbContext.BookCatalogs
                .Include(b => b.Authors)
                .FirstOrDefaultAsync(b => b.Id == catalogId);
        }

        var existing = await dbContext.BookCatalogs
            .Include(b => b.Authors)
            .FirstOrDefaultAsync(b => b.GoogleBooksId == googleBooksId);
        if (existing is not null)
        {
            return existing;
        }

        var volume = await googleBooks.GetByIdAsync(googleBooksId!);
        if (volume is null)
        {
            return null;
        }

        var catalog = await BuildFromVolumeAsync(volume, dbContext);
        dbContext.BookCatalogs.Add(catalog);
        return catalog;
    }

    // Last-resort manual entry after a search came back empty. Re-verifies by ISBN against the
    // local catalog and Google Books before trusting the hand-typed fields.
    public static async Task<BookCatalog> ResolveManualAsync(
        AddManualBookToLibraryDto dto,
        IGoogleBooksService googleBooks,
        BookExchangeContext dbContext)
    {
        BookCatalog? catalog = null;
        var isbn = dto.Isbn13 ?? dto.Isbn10;

        if (isbn is not null)
        {
            // 1. Does this ISBN already exist locally — as a Google-sourced OR a previously
            //    manual row? Either way, it's the same physical book; reuse it.
            catalog = await dbContext.BookCatalogs
                .Include(b => b.Authors)
                .Include(b => b.Genres)
                .FirstOrDefaultAsync(b =>
                    (dto.Isbn13 != null && b.ISBN13 == dto.Isbn13) ||
                    (dto.Isbn10 != null && b.ISBN10 == dto.Isbn10));

            // 2. Not cached locally — ask Google Books directly by ISBN. A missed search
            //    result (typo, different edition shown, etc.) shouldn't still let a
            //    duplicate/incorrect manual entry through if Google Books actually has it.
            if (catalog is null)
            {
                var volume = await googleBooks.GetByIsbnAsync(isbn);
                if (volume is not null)
                {
                    catalog = await BuildFromVolumeAsync(volume, dbContext);
                    dbContext.BookCatalogs.Add(catalog);
                }
            }
        }

        // 3. Truly not found anywhere (or no ISBN was provided at all, e.g. a zine with none) —
        //    this is the only case where the user's typed-in fields are actually trusted.
        if (catalog is null)
        {
            catalog = new BookCatalog
            {
                Title = dto.Title,
                ISBN10 = dto.Isbn10,
                ISBN13 = dto.Isbn13,
                Publisher = dto.Publisher,
                PublishedYear = dto.PublishedYear,
                PageCount = dto.PageCount,
                CoverImageUrl = dto.CoverImageUrl,
                Description = dto.Description,
                GoogleBooksId = null, // the defining trait of a genuinely manual catalog row
                Authors = await ResolveAuthorsAsync(dto.Authors, dbContext),
                Genres = await ResolveGenresAsync(dto.Genres ?? [], dbContext)
            };
            dbContext.BookCatalogs.Add(catalog);
        }

        return catalog;
    }

    // Builds a new BookCatalog from a Google Books result, resolving/creating its Author and
    // Genre rows along the way.
    private static async Task<BookCatalog> BuildFromVolumeAsync(BookSearchResultDto volume, BookExchangeContext dbContext) =>
        new()
        {
            Title = volume.Title,
            ISBN10 = volume.Isbn10,
            ISBN13 = volume.Isbn13,
            Publisher = volume.Publisher,
            PublishedYear = volume.PublishedYear,
            PageCount = volume.PageCount,
            CoverImageUrl = volume.CoverImageUrl,
            Description = volume.Description,
            GoogleBooksId = volume.GoogleBooksId,
            Authors = await ResolveAuthorsAsync(volume.Authors, dbContext),
            Genres = await ResolveGenresAsync(volume.Categories, dbContext)
        };

    // "Find or create" so the same author name is never duplicated across catalog rows.
    private static async Task<List<Author>> ResolveAuthorsAsync(List<string> authorNames, BookExchangeContext dbContext)
    {
        var authors = new List<Author>();
        foreach (var name in authorNames)
        {
            var existing = await dbContext.Authors.FirstOrDefaultAsync(a => a.Name == name);
            if (existing is null)
            {
                existing = new Author { Name = name };
                dbContext.Authors.Add(existing);
            }
            authors.Add(existing);
        }
        return authors;
    }

    // "Find or create" so the same genre name is never duplicated across catalog rows.
    private static async Task<List<Genre>> ResolveGenresAsync(List<string> categoryNames, BookExchangeContext dbContext)
    {
        var genres = new List<Genre>();
        foreach (var name in categoryNames)
        {
            var existing = await dbContext.Genres.FirstOrDefaultAsync(g => g.Name == name);
            if (existing is null)
            {
                existing = new Genre { Name = name };
                dbContext.Genres.Add(existing);
            }
            genres.Add(existing);
        }
        return genres;
    }
}
