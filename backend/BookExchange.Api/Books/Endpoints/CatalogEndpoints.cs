using BookExchange.Api.Data;
using BookExchange.Api.Books.Dtos;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Books.Mapping;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using BookExchange.Api.Books.Services;

namespace BookExchange.Api.Books.Endpoints;

// Endpoints keyed off BookCatalog (the canonical book, not a specific trade Listing) —
// reviews and personal-library ("bookshelf") entries both belong here since they're about
// a book's content/readership, independent of whether anyone currently has a copy to trade.
public static class CatalogEndpoints
{
    public static RouteGroupBuilder MapCatalogEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("catalog").WithParameterValidation();

        // GET /catalog/{catalogId} -> a book's own page data: details, average rating, the caller's
        // shelf status, and the Available listings of it. Public; MyShelfStatus/IsOwner need a caller.
        group.MapGet("/{catalogId}", async (
            int catalogId,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var catalog = await dbContext.BookCatalogs
                .Include(b => b.Authors)
                .Include(b => b.Genres)
                .FirstOrDefaultAsync(b => b.Id == catalogId);

            if (catalog is null)
            {
                return Results.NotFound();
            }

            var currentUserId = user.GetUserIdOrDefault();

            var reviewCount = await dbContext.Reviews.CountAsync(r => r.BookCatalogId == catalogId);
            decimal? averageRating = reviewCount == 0
                ? null
                : Math.Round(await dbContext.Reviews
                    .Where(r => r.BookCatalogId == catalogId)
                    .AverageAsync(r => r.Rating), 1);

            var listings = await dbContext.Listings
                .Include(l => l.Condition)
                .Include(l => l.Owner).ThenInclude(o => o!.Profile)
                .Where(l => l.BookCatalogId == catalogId && l.Status == ListingStatus.Available)
                .OrderByDescending(l => l.CreatedAt)
                .ToListAsync();

            ShelfStatus? myShelfStatus = null;
            if (currentUserId is not null)
            {
                myShelfStatus = await dbContext.LibraryEntries
                    .Where(e => e.BookCatalogId == catalogId && e.UserId == currentUserId)
                    .Select(e => (ShelfStatus?)e.Status)
                    .FirstOrDefaultAsync();
            }

            return Results.Ok(new BookDetailsDto(
                catalog.Id,
                catalog.Title,
                catalog.Authors.Select(a => a.Name).ToList(),
                catalog.Genres.Select(g => g.Name).ToList(),
                catalog.Publisher,
                catalog.PublishedYear,
                catalog.PageCount,
                catalog.CoverImageUrl,
                catalog.Description,
                averageRating,
                reviewCount,
                myShelfStatus?.ToString(),
                listings.Select(l => new BookListingDto(
                    l.Id,
                    l.Condition!.Name,
                    l.Notes,
                    l.OwnerId,
                    l.Owner?.Profile?.DisplayName ?? l.Owner?.UserName ?? "Unknown",
                    l.CreatedAt,
                    currentUserId is not null && currentUserId == l.OwnerId)).ToList()));
        });

        // POST /catalog/library -> add a search result to the caller's bookshelf, or update its
        // shelf status if it's already there (upsert — one entry per user per book). Provide
        // CatalogId (Local/Manual results) or GoogleBooksId (a Google Books result that may not
        // be cached yet). Listing the book for trade is a separate step: POST /books.
        group.MapPost("/library", async (
            AddBookToLibraryDto dto,
            ClaimsPrincipal user,
            IGoogleBooksService googleBooks,
            BookExchangeContext dbContext) =>
        {
            if (dto.CatalogId is null == dto.GoogleBooksId is null)
            {
                return Results.BadRequest("Provide exactly one of CatalogId or GoogleBooksId.");
            }

            var catalog = await BookCatalogResolver.ResolveAsync(dto.CatalogId, dto.GoogleBooksId, googleBooks, dbContext);
            if (catalog is null)
            {
                return Results.NotFound("Book not found.");
            }

            return Results.Ok(await UpsertLibraryEntryAsync(user.GetUserId(), catalog, dto.Status, dbContext));
        })
        .RequireAuthorization();

        // POST /catalog/manual -> last-resort manual entry that goes to the caller's bookshelf
        // (re-verifies the ISBN against the local catalog and Google Books first).
        group.MapPost("/manual", async (
            AddManualBookToLibraryDto dto,
            ClaimsPrincipal user,
            IGoogleBooksService googleBooks,
            BookExchangeContext dbContext) =>
        {
            var catalog = await BookCatalogResolver.ResolveManualAsync(dto, googleBooks, dbContext);
            return Results.Ok(await UpsertLibraryEntryAsync(user.GetUserId(), catalog, dto.Status, dbContext));
        })
        .RequireAuthorization();

        // GET /catalog/library/mine -> the current user's bookshelf
        group.MapGet("/library/mine", async (ClaimsPrincipal user, BookExchangeContext dbContext) =>
            await dbContext.LibraryEntries
                .Include(e => e.BookCatalog).ThenInclude(b => b!.Authors)
                .Where(e => e.UserId == user.GetUserId())
                .OrderByDescending(e => e.CreatedAt)
                .Select(e => e.ToDto())
                .ToListAsync())
            .RequireAuthorization();

        // GET /catalog/{catalogId}/reviews -> all reviews for a book (public; IsOwner needs the caller)
        group.MapGet("/{catalogId}/reviews", async (
            int catalogId,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var reviews = await dbContext.Reviews
                .Include(r => r.User).ThenInclude(u => u!.Profile)
                .Where(r => r.BookCatalogId == catalogId)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            var currentUserId = user.GetUserIdOrDefault();
            return Results.Ok(reviews.Select(r => r.ToDto(currentUserId)));
        });

        // POST /catalog/{catalogId}/reviews -> create a review; one per user per book
        // (enforced both here and by the unique index as a safety net).
        group.MapPost("/{catalogId}/reviews", async (
            int catalogId,
            CreateReviewDto dto,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var catalogExists = await dbContext.BookCatalogs.AnyAsync(b => b.Id == catalogId);
            if (!catalogExists)
            {
                return Results.NotFound("Book not found.");
            }

            var userId = user.GetUserId();

            var alreadyReviewed = await dbContext.Reviews
                .AnyAsync(r => r.BookCatalogId == catalogId && r.UserId == userId);
            if (alreadyReviewed)
            {
                return Results.Conflict("You have already reviewed this book.");
            }

            var review = new Review
            {
                BookCatalogId = catalogId,
                UserId = userId,
                Rating = dto.Rating,
                ReviewText = dto.ReviewText
            };

            dbContext.Reviews.Add(review);
            await dbContext.SaveChangesAsync();

            await dbContext.Entry(review).Reference(r => r.User).LoadAsync();
            if (review.User is not null)
            {
                await dbContext.Entry(review.User).Reference(u => u.Profile).LoadAsync();
            }

            return Results.Created($"/catalog/{catalogId}/reviews/{review.Id}", review.ToDto(userId));
        })
        .RequireAuthorization();

        // PATCH /catalog/{catalogId}/reviews/{reviewId} -> owner-only partial update
        group.MapPatch("/{catalogId}/reviews/{reviewId}", async (
            int catalogId,
            int reviewId,
            UpdateReviewDto dto,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var review = await dbContext.Reviews
                .Include(r => r.User).ThenInclude(u => u!.Profile)
                .FirstOrDefaultAsync(r => r.Id == reviewId && r.BookCatalogId == catalogId);

            if (review is null)
            {
                return Results.NotFound();
            }

            if (review.UserId != user.GetUserId())
            {
                return Results.Forbid();
            }

            if (dto.Rating is not null)
            {
                review.Rating = dto.Rating.Value;
            }

            if (dto.ReviewText is not null)
            {
                review.ReviewText = dto.ReviewText;
            }

            review.UpdatedAt = DateTime.UtcNow;

            await dbContext.SaveChangesAsync();

            return Results.Ok(review.ToDto(review.UserId));
        })
        .RequireAuthorization();

        // DELETE /catalog/{catalogId}/reviews/{reviewId} -> owner-only delete
        group.MapDelete("/{catalogId}/reviews/{reviewId}", async (
            int catalogId,
            int reviewId,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var review = await dbContext.Reviews
                .FirstOrDefaultAsync(r => r.Id == reviewId && r.BookCatalogId == catalogId);

            if (review is null)
            {
                return Results.NotFound();
            }

            if (review.UserId != user.GetUserId())
            {
                return Results.Forbid();
            }

            dbContext.Reviews.Remove(review);
            await dbContext.SaveChangesAsync();

            return Results.NoContent();
        })
        .RequireAuthorization();

        // PATCH /catalog/{catalogId}/library -> change the caller's shelf status and/or whether they own a copy
        group.MapPatch("/{catalogId}/library", async (
            int catalogId,
            UpdateLibraryEntryDto dto,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var entry = await dbContext.LibraryEntries
                .Include(e => e.BookCatalog).ThenInclude(b => b!.Authors)
                .FirstOrDefaultAsync(e => e.BookCatalogId == catalogId && e.UserId == user.GetUserId());

            if (entry is null)
            {
                return Results.NotFound();
            }

            if (dto.Status is not null)
            {
                entry.Status = dto.Status.Value;
            }
            if (dto.OwnsCopy is not null)
            {
                entry.OwnsCopy = dto.OwnsCopy.Value;
            }
            entry.UpdatedAt = DateTime.UtcNow;

            await dbContext.SaveChangesAsync();
            return Results.Ok(entry.ToDto());
        })
        .RequireAuthorization();

        // DELETE /catalog/{catalogId}/library -> remove this book from the caller's bookshelf
        // (blocked while they still have an open listing of it — see below).
        group.MapDelete("/{catalogId}/library", async (
            int catalogId,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var userId = user.GetUserId();
            var entry = await dbContext.LibraryEntries
                .FirstOrDefaultAsync(e => e.BookCatalogId == catalogId && e.UserId == userId);

            if (entry is null)
            {
                return Results.NotFound();
            }

            var hasOpenListing = await dbContext.Listings.AnyAsync(l =>
                l.BookCatalogId == catalogId && l.OwnerId == userId &&
                (l.Status == ListingStatus.Available || l.Status == ListingStatus.InTrade));
            if (hasOpenListing)
            {
                return Results.Conflict("Take down your listing of this book before removing it from your library.");
            }

            dbContext.LibraryEntries.Remove(entry);
            await dbContext.SaveChangesAsync();

            return Results.NoContent();
        })
        .RequireAuthorization();

        return group;
    }

    // Creates or updates the caller's entry for a catalog row. The catalog may be brand new
    // (no Id yet), so the entry is linked through the navigation, not BookCatalogId.
    private static async Task<LibraryEntryDto> UpsertLibraryEntryAsync(
        string userId,
        BookCatalog catalog,
        ShelfStatus status,
        BookExchangeContext dbContext)
    {
        var entry = catalog.Id == 0
            ? null
            : await dbContext.LibraryEntries.FirstOrDefaultAsync(e => e.BookCatalogId == catalog.Id && e.UserId == userId);

        if (entry is null)
        {
            entry = new LibraryEntry { UserId = userId, BookCatalog = catalog, Status = status };
            dbContext.LibraryEntries.Add(entry);
        }
        else
        {
            entry.Status = status;
            entry.UpdatedAt = DateTime.UtcNow;
            entry.BookCatalog = catalog;
        }

        await dbContext.SaveChangesAsync();
        return entry.ToDto();
    }
}
