using BookExchange.Api.Data;
using BookExchange.Api.Books.Dtos;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Books.Mapping;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace BookExchange.Api.Books.Endpoints;

// Endpoints keyed off BookCatalog (the canonical book, not a specific trade Listing) —
// reviews and personal-library ("bookshelf") entries both belong here since they're about
// a book's content/readership, independent of whether anyone currently has a copy to trade.
public static class CatalogEndpoints
{
    public static RouteGroupBuilder MapCatalogEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("catalog").WithParameterValidation();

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

        // POST /catalog/{catalogId}/library -> add this book to the caller's bookshelf, or
        // update its shelf status if it's already there (upsert — one entry per user per book).
        group.MapPost("/{catalogId}/library", async (
            int catalogId,
            AddToLibraryDto dto,
            ClaimsPrincipal user,
            BookExchangeContext dbContext) =>
        {
            var userId = user.GetUserId();

            var entry = await dbContext.LibraryEntries
                .Include(e => e.BookCatalog).ThenInclude(b => b!.Authors)
                .FirstOrDefaultAsync(e => e.BookCatalogId == catalogId && e.UserId == userId);

            if (entry is null)
            {
                var catalogExists = await dbContext.BookCatalogs.AnyAsync(b => b.Id == catalogId);
                if (!catalogExists)
                {
                    return Results.NotFound("Book not found.");
                }

                entry = new LibraryEntry
                {
                    BookCatalogId = catalogId,
                    UserId = userId,
                    Status = dto.Status
                };
                dbContext.LibraryEntries.Add(entry);
            }
            else
            {
                entry.Status = dto.Status;
                entry.UpdatedAt = DateTime.UtcNow;
            }

            await dbContext.SaveChangesAsync();

            // Freshly-added entries don't have BookCatalog/Authors loaded yet — ToDto() needs them.
            if (entry.BookCatalog is null)
            {
                await dbContext.Entry(entry).Reference(e => e.BookCatalog).LoadAsync();
                await dbContext.Entry(entry.BookCatalog!).Collection(b => b.Authors).LoadAsync();
            }

            return Results.Ok(entry.ToDto());
        })
        .RequireAuthorization();

        // DELETE /catalog/{catalogId}/library -> remove this book from the caller's bookshelf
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

            dbContext.LibraryEntries.Remove(entry);
            await dbContext.SaveChangesAsync();

            return Results.NoContent();
        })
        .RequireAuthorization();

        return group;
    }
}
