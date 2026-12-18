using BookExchange.Api.Data;
using BookExchange.Api.Books.Dtos;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Books.Mapping;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using BookExchange.Api.Books.Services;


namespace BookExchange.Api.Books.Endpoints;

public static class BooksEndpoints
{
    const string GetBookEndpointName = "GetBook";

    public static RouteGroupBuilder MapBooksEndpoints(this WebApplication app) 
    {
        var group = app.MapGroup("books").WithParameterValidation();

        // GET /books/search?q=hobbit  -> local catalog first (title/author/ISBN/genre), Google Books as fallback (see above)
        group.MapGet("/search", async (string q, BookExchangeContext dbContext, IGoogleBooksService googleBooks) =>
        {
            var localMatches = await dbContext.BookCatalogs
                .Include(b => b.Authors)
                .Include(b => b.Genres)
                .Where(b =>
                    EF.Functions.Like(b.Title, $"%{q}%") ||
                    b.Authors.Any(a => EF.Functions.Like(a.Name, $"%{q}%")) ||
                    b.Genres.Any(g => EF.Functions.Like(g.Name, $"%{q}%")) ||
                    (b.ISBN10 != null && b.ISBN10 == q) ||
                    (b.ISBN13 != null && b.ISBN13 == q))
                .Select(b => b.ToSearchResultDto())
                .ToListAsync();

            IReadOnlyList<BookSearchResultDto> googleMatches;
            try
            {
                googleMatches = await googleBooks.SearchAsync(q);
            }
            catch (HttpRequestException)
            {
                googleMatches = [];
            }

            // Local entries win; drop Google volumes already cached locally.
            var knownGoogleIds = localMatches.Where(l => l.GoogleBooksId is not null).Select(l => l.GoogleBooksId!).ToHashSet();
            var knownIsbns = localMatches
                .SelectMany(l => new[] { l.Isbn10, l.Isbn13 })
                .Where(i => !string.IsNullOrEmpty(i))
                .ToHashSet();

            var merged = localMatches.Concat(googleMatches.Where(g =>
                !knownGoogleIds.Contains(g.GoogleBooksId!) &&
                !(g.Isbn10 is not null && knownIsbns.Contains(g.Isbn10)) &&
                !(g.Isbn13 is not null && knownIsbns.Contains(g.Isbn13))));

            return Results.Ok(merged.ToList());
        });

        // GET /books  -> list all active listings, except the caller's own
        group.MapGet("/", async (BookExchangeContext dbContext, ClaimsPrincipal user) =>
        {
            var currentUserId = user.GetUserIdOrDefault();
            return await dbContext.Listings
                .Include(l => l.BookCatalog).ThenInclude(b => b!.Authors)
                .Include(l => l.BookCatalog).ThenInclude(b => b!.Genres)
                .Include(l => l.Condition)
                .Include(l => l.Owner).ThenInclude(o => o!.Profile)
                .Where(l => l.Status == ListingStatus.Available && (currentUserId == null || l.OwnerId != currentUserId))
                .OrderByDescending(l => l.CreatedAt)
                .Select(l => l.ToSummaryDto())
                .ToListAsync();
        });

        // GET /books/mine -> the current user's listings, including ones mid-trade or traded
        // (their Status shows it); only listings they've taken down are left out.
        group.MapGet("/mine", async (BookExchangeContext dbContext, ClaimsPrincipal user) =>
            await dbContext.Listings
                .Include(l => l.BookCatalog).ThenInclude(b => b!.Authors)
                .Include(l => l.BookCatalog).ThenInclude(b => b!.Genres)
                .Include(l => l.Condition)
                .Include(l => l.Owner).ThenInclude(o => o!.Profile)
                .Where(l => l.OwnerId == user.GetUserId() && l.Status != ListingStatus.Removed)
                .Select(l => l.ToSummaryDto())
                .ToListAsync())
            .RequireAuthorization();

        // GET /books/1 -> one listing's full details
        group.MapGet("/{id}", async (int id, BookExchangeContext dbContext, ClaimsPrincipal user) =>
        {
            var listing = await dbContext.Listings
                .Include(l => l.BookCatalog).ThenInclude(b => b!.Authors)
                .Include(l => l.BookCatalog).ThenInclude(b => b!.Genres)
                .Include(l => l.Condition)
                .Include(l => l.Owner).ThenInclude(o => o!.Profile)
                .FirstOrDefaultAsync(l => l.Id == id);

            // Anonymous requests are allowed here, so the owner ID must be resolved without
            // throwing — IsOwner simply comes back false when there's no logged-in user.
            var currentUserId = user.GetUserIdOrDefault();

            // Listings that aren't Available (in a trade, traded, taken down) are hidden from
            // everyone except their owner.
            if (listing is null || (listing.Status != ListingStatus.Available && listing.OwnerId != currentUserId))
            {
                return Results.NotFound();
            }

            return Results.Ok(listing.ToDetailsDto(currentUserId));
        })
        .WithName(GetBookEndpointName);

        // POST /books  -> list a book from the caller's library for trade/giveaway. Books enter
        // the system through the library endpoints (POST /catalog/library, POST /catalog/manual),
        // so the book must already be in the caller's library.
        group.MapPost("/", async (
            CreateListingDto dto,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var userId = user.GetUserId();

            var inLibrary = await dbContext.LibraryEntries
                .AnyAsync(e => e.UserId == userId && e.BookCatalogId == dto.CatalogId);
            if (!inLibrary)
            {
                return Results.BadRequest("Add this book to your library before listing it.");
            }

            if (!await dbContext.Condition.AnyAsync(c => c.Id == dto.ConditionId))
            {
                return Results.BadRequest("Condition not found.");
            }

            var listing = new Listing
            {
                BookCatalogId = dto.CatalogId,
                OwnerId = userId,
                ConditionId = dto.ConditionId,
                Notes = dto.Notes,
                Status = ListingStatus.Available
            };

            dbContext.Listings.Add(listing);
            await dbContext.SaveChangesAsync();

            await LoadDetailsNavigationsAsync(listing, dbContext);
            return Results.CreatedAtRoute(GetBookEndpointName, new { id = listing.Id }, listing.ToDetailsDto(userId));
        })
        .RequireAuthorization();

        // PATCH /books/5 -> owner-only partial update of Notes and Condition on an Available
        // listing. Status is deliberately not editable here: it's driven by the backend as a
        // trade progresses (see DELETE below for the one owner-initiated change). PATCH (not PUT)
        // because UpdateListingDto's fields are all optional and null means "leave unchanged"
        // rather than "reset" — a partial-modification contract, not a full-resource-replacement
        // one. Mirrors the IsOwner flag from GET /books/{id}: only the listing's owner may call
        // this, everyone else gets 403.
        group.MapPatch("/{id}", async (
            int id,
            UpdateListingDto dto,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var listing = await dbContext.Listings
                .Include(l => l.BookCatalog).ThenInclude(b => b!.Authors)
                .Include(l => l.BookCatalog).ThenInclude(b => b!.Genres)
                .Include(l => l.Condition)
                .Include(l => l.Owner).ThenInclude(o => o!.Profile)
                .FirstOrDefaultAsync(l => l.Id == id);

            if (listing is null)
            {
                return Results.NotFound();
            }

            if (listing.OwnerId != user.GetUserId())
            {
                return Results.Forbid();
            }

            if (listing.Status != ListingStatus.Available)
            {
                return Results.Conflict("Only available listings can be edited.");
            }

            if (dto.ConditionId is not null)
            {
                // Assigning the navigation directly (rather than just ConditionId) so the
                // already-loaded Condition reference reflects the change for ToDetailsDto() below —
                // EF won't re-run Reference().LoadAsync() once a navigation is marked loaded.
                var condition = await dbContext.Condition.FindAsync(dto.ConditionId.Value);
                if (condition is null)
                {
                    return Results.BadRequest("Condition not found.");
                }

                listing.Condition = condition;
                listing.ConditionId = condition.Id;
            }

            if (dto.Notes is not null)
            {
                listing.Notes = dto.Notes;
            }

            listing.UpdatedAt = DateTime.UtcNow;

            await dbContext.SaveChangesAsync();

            return Results.Ok(listing.ToDetailsDto(listing.OwnerId));
        })
        .RequireAuthorization();

        // DELETE /books/5 -> owner takes down their own Available listing (soft delete: Status
        // becomes Removed so trade history is preserved). Listings that are Pending or already
        // Exchanged are in the middle of / part of a trade, so the owner can't pull them.
        group.MapDelete("/{id}", async (int id, ClaimsPrincipal user, BookExchangeContext dbContext) =>
        {
            var listing = await dbContext.Listings.FirstOrDefaultAsync(l => l.Id == id);

            if (listing is null)
            {
                return Results.NotFound();
            }

            if (listing.OwnerId != user.GetUserId())
            {
                return Results.Forbid();
            }

            if (listing.Status == ListingStatus.Removed)
            {
                return Results.NoContent();
            }

            if (listing.Status != ListingStatus.Available)
            {
                return Results.Conflict("Only available listings can be taken down.");
            }

            listing.Status = ListingStatus.Removed;
            listing.UpdatedAt = DateTime.UtcNow;
            await dbContext.SaveChangesAsync();

            return Results.NoContent();
        })
        .RequireAuthorization();

        return group;
    }

    // After SaveChangesAsync, the navigations ToDetailsDto() needs (BookCatalog with Authors/Genres,
    // Condition, Owner/Profile) aren't loaded on a freshly-created Listing — load them explicitly.
    private static async Task LoadDetailsNavigationsAsync(Listing listing, BookExchangeContext dbContext)
    {
        await dbContext.Entry(listing).Reference(l => l.BookCatalog).LoadAsync();
        await dbContext.Entry(listing.BookCatalog!).Collection(b => b.Authors).LoadAsync();
        await dbContext.Entry(listing.BookCatalog!).Collection(b => b.Genres).LoadAsync();
        await dbContext.Entry(listing).Reference(l => l.Condition).LoadAsync();
        await dbContext.Entry(listing).Reference(l => l.Owner).LoadAsync();
        if (listing.Owner is not null)
        {
            await dbContext.Entry(listing.Owner).Reference(o => o.Profile).LoadAsync();
        }
    }
}
