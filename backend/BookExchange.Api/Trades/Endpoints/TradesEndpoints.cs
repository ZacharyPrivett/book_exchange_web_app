using BookExchange.Api.Books.Entities;
using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Books.Mapping;
using BookExchange.Api.Data;
using BookExchange.Api.Legal;
using BookExchange.Api.Trades.Dtos;
using BookExchange.Api.Trades.Entities;
using BookExchange.Api.Trades.Hubs;
using BookExchange.Api.Trades.Mapping;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace BookExchange.Api.Trades.Endpoints;

public static class TradesEndpoints
{
    private const string GetTradeEndpointName = "GetTrade";

    public static RouteGroupBuilder MapTradesEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("trades")
            .WithTags("Trades")
            .RequireAuthorization();

        group.MapPost("/", CreateTrade).WithName("CreateTrade");
        group.MapPost("/{id:int}/items", AddTradeItems).WithName("AddTradeItems");
        group.MapGet("/mine", GetMyTrades).WithName("GetMyTrades");
        group.MapGet("/{id:int}", GetTrade).WithName(GetTradeEndpointName);
        group.MapGet("/{id:int}/messages", GetMessages).WithName("GetTradeMessages");
        group.MapGet("/{id:int}/partner/listings", GetPartnerListings).WithName("GetTradePartnerListings");
        group.MapPost("/{id:int}/accept", AcceptTrade).WithName("AcceptTrade");
        group.MapPost("/{id:int}/decline", DeclineTrade).WithName("DeclineTrade");
        group.MapPost("/{id:int}/cancel", CancelTrade).WithName("CancelTrade");
        group.MapPost("/{id:int}/exchanged", MarkExchanged).WithName("MarkExchanged");
        group.MapPost("/{id:int}/ready-to-return", MarkReadyToReturn).WithName("MarkReadyToReturn");
        group.MapPost("/{id:int}/complete", MarkComplete).WithName("MarkComplete");
        group.MapPost("/{id:int}/listings/{listingId:int}/decision", DecideOnTheFlyListing)
            .WithName("DecideOnTheFlyListing");
        group.MapPost("/{id:int}/report", ReportTrade).WithName("ReportTrade");

        return group;
    }

    // Creates a trade request for one of the caller's listed books. The caller may bundle
    // their own available listings and/or brand-new books, which become Private listings.
    private static async Task<IResult> CreateTrade(
        CreateTradeDto dto,
        ClaimsPrincipal user,
        BookExchangeContext db,
        IHubContext<TradeHub> hub)
    {
        var requesterId = user.GetUserId();

        var requested = await db.Listings.FirstOrDefaultAsync(l => l.Id == dto.ListingId);
        if (requested is null)
        {
            return Results.NotFound();
        }
        if (requested.OwnerId == requesterId)
        {
            return Results.BadRequest("You can't request your own book.");
        }
        if (requested.Status != ListingStatus.Available)
        {
            return Results.Conflict("This book isn't available for trade.");
        }
        if (await IsBlockedAsync(db, requesterId, requested.OwnerId))
        {
            return Results.BadRequest("You can't trade with this user.");
        }

        var alreadyRequested = await db.Trades.AnyAsync(t =>
            t.RequesterId == requesterId &&
            t.Status == TradeStatus.Requested &&
            t.Items.Any(i => i.Side == TradeItemSide.Requested && i.ListingId == requested.Id));
        if (alreadyRequested)
        {
            return Results.Conflict("You already have a pending request for this book.");
        }

        var offeredIds = (dto.OfferedListingIds ?? []).Distinct().ToList();
        if (offeredIds.Contains(requested.Id))
        {
            return Results.BadRequest("A book can't be offered in exchange for itself.");
        }

        var (offerError, offeredItems) = await BuildOfferedItemsAsync(
            db, requesterId, dto.OfferedListingIds, dto.NewBooks, new HashSet<int>());
        if (offerError is not null)
        {
            return Results.BadRequest(offerError);
        }

        var trade = new Trade { RequesterId = requesterId, OwnerId = requested.OwnerId };
        trade.Items.Add(new TradeItem { Listing = requested, Side = TradeItemSide.Requested });
        foreach (var item in offeredItems)
        {
            trade.Items.Add(item);
        }

        db.Trades.Add(trade);
        await db.SaveChangesAsync();

        var created = await LoadTradeAsync(db, trade.Id);
        var dtoResult = await PublishAsync(created!, hub);
        return Results.CreatedAtRoute(GetTradeEndpointName, new { id = trade.Id }, dtoResult);
    }

    // Adds books to a request the owner hasn't accepted yet. Accepted and closed trades are locked.
    private static async Task<IResult> AddTradeItems(
        int id,
        AddTradeItemsDto dto,
        ClaimsPrincipal user,
        BookExchangeContext db,
        IHubContext<TradeHub> hub)
    {
        var userId = user.GetUserId();
        var trade = await FindParticipantTradeAsync(db, id, userId);
        if (trade is null)
        {
            return Results.NotFound();
        }
        if (trade.RequesterId != userId)
        {
            return Results.Forbid();
        }
        if (trade.Status != TradeStatus.Requested)
        {
            return Results.Conflict("Books can only be added to a pending request.");
        }

        var (error, items) = await BuildOfferedItemsAsync(
            db, userId, dto.OfferedListingIds, dto.NewBooks, trade.Items.Select(i => i.ListingId).ToHashSet());
        if (error is not null)
        {
            return Results.BadRequest(error);
        }
        if (items.Count == 0)
        {
            return Results.BadRequest("Add at least one book.");
        }

        foreach (var item in items)
        {
            trade.Items.Add(item);
        }
        // Any change to the books clears both acceptances, so both parties accept the final list.
        trade.RequesterAcceptedAt = null;
        trade.OwnerAcceptedAt = null;
        trade.RequesterSafetyVersion = null;
        trade.OwnerSafetyVersion = null;
        trade.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        // Reload so new listings come back with their BookCatalog for the DTO mapping.
        var reloaded = await LoadTradeAsync(db, trade.Id);
        return Results.Ok(await PublishAsync(reloaded!, hub));
    }

    // Validates the requester's offered books and builds their trade items. Each new book becomes a
    // Private listing owned by the requester, and is added to their library if it isn't already there.
    private static async Task<(string? Error, List<TradeItem> Items)> BuildOfferedItemsAsync(
        BookExchangeContext db,
        string requesterId,
        List<int>? offeredListingIds,
        List<NewTradeBookDto>? newBooks,
        ISet<int> listingIdsAlreadyInTrade)
    {
        var offeredIds = (offeredListingIds ?? []).Distinct().ToList();
        if (offeredIds.Any(listingIdsAlreadyInTrade.Contains))
        {
            return ("That book is already part of this trade.", new List<TradeItem>());
        }

        var offered = await db.Listings.Where(l => offeredIds.Contains(l.Id)).ToListAsync();
        if (offered.Count != offeredIds.Count ||
            offered.Any(l => l.OwnerId != requesterId || l.Status != ListingStatus.Available))
        {
            return ("Offered books must be your available listings.", new List<TradeItem>());
        }

        newBooks ??= [];
        if (newBooks.Count > 0)
        {
            var catalogIds = newBooks.Select(b => b.CatalogId).Distinct().ToList();
            var conditionIds = newBooks.Select(b => b.ConditionId).Distinct().ToList();
            if (await db.BookCatalogs.CountAsync(b => catalogIds.Contains(b.Id)) != catalogIds.Count)
            {
                return ("One or more books were not found.", new List<TradeItem>());
            }
            if (await db.Condition.CountAsync(c => conditionIds.Contains(c.Id)) != conditionIds.Count)
            {
                return ("Condition not found.", new List<TradeItem>());
            }
        }

        var items = offered
            .Select(l => new TradeItem { Listing = l, Side = TradeItemSide.Offered })
            .ToList();

        foreach (var book in newBooks)
        {
            // Keep the bookshelf in sync: a listed book must also be in the owner's library.
            var inLibrary = await db.LibraryEntries.AnyAsync(e =>
                e.UserId == requesterId && e.BookCatalogId == book.CatalogId);
            if (!inLibrary)
            {
                db.LibraryEntries.Add(new LibraryEntry { UserId = requesterId, BookCatalogId = book.CatalogId });
            }

            var listing = new Listing
            {
                BookCatalogId = book.CatalogId,
                OwnerId = requesterId,
                ConditionId = book.ConditionId,
                Notes = book.Notes,
                Status = ListingStatus.Private
            };
            items.Add(new TradeItem
            {
                Listing = listing,
                Side = TradeItemSide.Offered,
                CreatedOnTheFly = true
            });
        }

        return (null, items);
    }


    private static async Task<IResult> GetMyTrades(ClaimsPrincipal user, BookExchangeContext db)
    {
        var userId = user.GetUserId();
        var trades = await TradesWithDetails(db)
            .Where(t => t.RequesterId == userId || t.OwnerId == userId)
            .OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt)
            .ToListAsync();

        return Results.Ok(trades.Select(t => t.ToDetailsDto()).ToList());
    }

    private static async Task<IResult> GetTrade(int id, ClaimsPrincipal user, BookExchangeContext db)
    {
        var trade = await FindParticipantTradeAsync(db, id, user.GetUserId());
        return trade is null ? Results.NotFound() : Results.Ok(trade.ToDetailsDto());
    }

    // Full message history for a trade. Chat stays readable after the trade ends.
    private static async Task<IResult> GetMessages(int id, ClaimsPrincipal user, BookExchangeContext db)
    {
        var userId = user.GetUserId();
        var trade = await db.Trades.AsNoTracking().FirstOrDefaultAsync(t =>
            t.Id == id && (t.RequesterId == userId || t.OwnerId == userId));
        if (trade is null)
        {
            return Results.NotFound();
        }

        var messages = await db.TradeMessages
            .AsNoTracking()
            .Where(m => m.TradeId == id)
            .OrderBy(m => m.SentAt)
            .ToListAsync();

        var names = await db.UserProfiles
            .AsNoTracking()
            .Where(p => p.UserId == trade.RequesterId || p.UserId == trade.OwnerId)
            .ToDictionaryAsync(p => p.UserId, p => p.DisplayName);

        return Results.Ok(messages.Select(m => m.ToDto(names.GetValueOrDefault(m.SenderId, "Unknown"))).ToList());
    }

    // The other participant's Available listings, so both sides can see what the other has up for trade.
    // Only participants of the trade can ask.
    private static async Task<IResult> GetPartnerListings(int id, ClaimsPrincipal user, BookExchangeContext db)
    {
        var userId = user.GetUserId();
        var trade = await db.Trades.AsNoTracking().FirstOrDefaultAsync(t =>
            t.Id == id && (t.RequesterId == userId || t.OwnerId == userId));
        if (trade is null)
        {
            return Results.NotFound();
        }

        var partnerId = trade.RequesterId == userId ? trade.OwnerId : trade.RequesterId;
        var listings = await db.Listings
            .AsNoTracking()
            .Include(l => l.BookCatalog).ThenInclude(b => b!.Authors)
            .Include(l => l.BookCatalog).ThenInclude(b => b!.Genres)
            .Include(l => l.Condition)
            .Include(l => l.Owner).ThenInclude(o => o!.Profile)
            .Where(l => l.OwnerId == partnerId && l.Status == ListingStatus.Available)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync();

        return Results.Ok(listings.Select(l => l.ToSummaryDto()).ToList());
    }

    // Either party accepts a pending request. The trade becomes Accepted once both have, and only then are its
    // books locked as InTrade. Acceptance can happen in either order.
    private static async Task<IResult> AcceptTrade(int id, AcceptTradeDto dto, ClaimsPrincipal user, BookExchangeContext db, IHubContext<TradeHub> hub)
    {
        var safetyError = LegalVersions.ValidateTradeSafety(dto.SafetyVersion);
        if (safetyError != null)
        {
            return Results.BadRequest(safetyError);
        }

        var userId = user.GetUserId();
        var trade = await FindParticipantTradeAsync(db, id, userId);
        if (trade is null)
        {
            return Results.NotFound();
        }
        if (trade.Status != TradeStatus.Requested)
        {
            return Results.Conflict("Only pending requests can be accepted.");
        }
        if (await IsBlockedAsync(db, trade.RequesterId, trade.OwnerId))
        {
            return Results.Conflict("You can't trade with this user.");
        }

        var allReady = trade.Items.All(i =>
            i.Listing!.Status == (i.CreatedOnTheFly ? ListingStatus.Private : ListingStatus.Available));
        if (!allReady)
        {
            return Results.Conflict("One or more books in this trade are no longer available.");
        }

        var now = DateTime.UtcNow;
        if (trade.RequesterId == userId)
        {
            trade.RequesterAcceptedAt ??= now;
            trade.RequesterSafetyVersion ??= dto.SafetyVersion;
        }
        else
        {
            trade.OwnerAcceptedAt ??= now;
            trade.OwnerSafetyVersion ??= dto.SafetyVersion;
        }
        trade.UpdatedAt = now;

        if (trade.RequesterAcceptedAt is null || trade.OwnerAcceptedAt is null)
        {
            await db.SaveChangesAsync();
            return Results.Ok(await PublishAsync(trade, hub));
        }

        trade.Status = TradeStatus.Accepted;
        foreach (var item in trade.Items)
        {
            item.Listing!.Status = ListingStatus.InTrade;
        }
        await db.SaveChangesAsync();

        // Requests that wanted any of these books can no longer be accepted.
        var conflicts = await TradeRules.DeclineConflictingRequestsAsync(db, trade);
        await db.SaveChangesAsync();
        foreach (var conflict in conflicts)
        {
            await PublishAsync(conflict, hub);
        }

        return Results.Ok(await PublishAsync(trade, hub));
    }


    // Owner declines a pending request. On-the-fly listings stay Private until the creator decides.
    private static async Task<IResult> DeclineTrade(int id, ClaimsPrincipal user, BookExchangeContext db, IHubContext<TradeHub> hub)
    {
        var userId = user.GetUserId();
        var trade = await FindParticipantTradeAsync(db, id, userId);
        if (trade is null)
        {
            return Results.NotFound();
        }
        if (trade.OwnerId != userId)
        {
            return Results.Forbid();
        }
        if (trade.Status != TradeStatus.Requested)
        {
            return Results.Conflict("Only pending requests can be declined.");
        }

        trade.Status = TradeStatus.Declined;
        trade.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return Results.Ok(await PublishAsync(trade, hub));
    }

    // Either party can cancel a request or an accepted trade. Accepted trades restore their books.
    private static async Task<IResult> CancelTrade(int id, ClaimsPrincipal user, BookExchangeContext db, IHubContext<TradeHub> hub)
    {
        var trade = await FindParticipantTradeAsync(db, id, user.GetUserId());
        if (trade is null)
        {
            return Results.NotFound();
        }
        if (trade.Status is not (TradeStatus.Requested or TradeStatus.Accepted))
        {
            return Results.Conflict("This trade can no longer be cancelled.");
        }

        if (trade.Status == TradeStatus.Accepted)
        {
            TradeRules.ReleaseBooks(trade);
        }

        trade.Status = TradeStatus.Cancelled;
        trade.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return Results.Ok(await PublishAsync(trade, hub));
    }

    // Both parties confirm the books have changed hands. Once both have, the trade is Exchanged, the listings are
    // Exchanged, and each party's received book is added to their library as Currently reading.
    // Each party must say whether they still own a copy of every book they are giving away. A "no" clears OwnsCopy
    // in their library; the listing closes either way, since it was tied to that copy.
    private static async Task<IResult> MarkExchanged(int id, MarkExchangedDto dto, ClaimsPrincipal user, BookExchangeContext db, IHubContext<TradeHub> hub)
    {
        var userId = user.GetUserId();
        var trade = await FindParticipantTradeAsync(db, id, userId);
        if (trade is null)
        {
            return Results.NotFound();
        }
        if (trade.Status != TradeStatus.Accepted)
        {
            return Results.Conflict("Only accepted trades can be marked exchanged.");
        }

        var now = DateTime.UtcNow;
        var alreadyMarked = trade.RequesterId == userId ? trade.RequesterExchangedAt is not null : trade.OwnerExchangedAt is not null;
        if (!alreadyMarked)
        {
            var givenAway = trade.Items.Where(i => i.Listing!.OwnerId == userId).ToList();
            var answeredIds = dto.Copies.Select(c => c.ListingId).ToHashSet();
            if (dto.Copies.Count != givenAway.Count
                || answeredIds.Count != dto.Copies.Count
                || givenAway.Any(i => !answeredIds.Contains(i.ListingId)))
            {
                return Results.BadRequest("Answer whether you still own a copy of each book you are giving away, exactly once.");
            }

            var stillOwns = dto.Copies.ToDictionary(c => c.ListingId, c => c.StillOwnsCopy);
            foreach (var item in givenAway.Where(i => !stillOwns[i.ListingId]))
            {
                var entry = await db.LibraryEntries.FirstOrDefaultAsync(e =>
                    e.UserId == userId && e.BookCatalogId == item.Listing!.BookCatalogId);
                if (entry is not null)
                {
                    entry.OwnsCopy = false;
                    entry.UpdatedAt = now;
                }
            }
        }

        if (trade.RequesterId == userId)
        {
            trade.RequesterExchangedAt ??= now;
        }
        else
        {
            trade.OwnerExchangedAt ??= now;
        }

        if (trade.RequesterExchangedAt is not null && trade.OwnerExchangedAt is not null)
        {
            trade.Status = TradeStatus.Exchanged;
            foreach (var item in trade.Items)
            {
                item.Listing!.Status = ListingStatus.Exchanged;

                // Requested-side books belong to the owner, so the requester receives them. Offered-side books go the other way.
                var receiverId = item.Side == TradeItemSide.Requested ? trade.RequesterId : trade.OwnerId;
                await AddCurrentlyReadingAsync(db, receiverId, item.Listing.BookCatalogId, now);
            }
        }

        trade.UpdatedAt = now;
        await db.SaveChangesAsync();

        return Results.Ok(await PublishAsync(trade, hub));
    }

    // Both parties confirm they've read the book and are ready to send it back. Once both have, the trade is ReturnInProgress.
    private static async Task<IResult> MarkReadyToReturn(int id, ClaimsPrincipal user, BookExchangeContext db, IHubContext<TradeHub> hub)
    {
        var userId = user.GetUserId();
        var trade = await FindParticipantTradeAsync(db, id, userId);
        if (trade is null)
        {
            return Results.NotFound();
        }
        if (trade.Status != TradeStatus.Exchanged)
        {
            return Results.Conflict("Only exchanged trades can be marked ready to return.");
        }

        var now = DateTime.UtcNow;
        if (trade.RequesterId == userId)
        {
            trade.RequesterReadyToReturnAt ??= now;
        }
        else
        {
            trade.OwnerReadyToReturnAt ??= now;
        }

        if (trade.RequesterReadyToReturnAt is not null && trade.OwnerReadyToReturnAt is not null)
        {
            trade.Status = TradeStatus.ReturnInProgress;
            foreach (var item in trade.Items)
            {
                item.Listing!.Status = ListingStatus.ReturnInProgress;

                // Both parties have now read what they received, so the received book is no longer "Currently reading".
                var receiverId = item.Side == TradeItemSide.Requested ? trade.RequesterId : trade.OwnerId;
                var entry = await db.LibraryEntries.FirstOrDefaultAsync(e =>
                    e.UserId == receiverId && e.BookCatalogId == item.Listing.BookCatalogId);
                if (entry is not null)
                {
                    entry.Status = ShelfStatus.Read;
                    entry.UpdatedAt = now;
                }
            }
        }

        trade.UpdatedAt = now;
        await db.SaveChangesAsync();

        return Results.Ok(await PublishAsync(trade, hub));
    }

    // Both parties confirm the books are back with their owners. The trade is Complete once both have.
    private static async Task<IResult> MarkComplete(int id, ClaimsPrincipal user, BookExchangeContext db, IHubContext<TradeHub> hub)
    {
        var userId = user.GetUserId();
        var trade = await FindParticipantTradeAsync(db, id, userId);
        if (trade is null)
        {
            return Results.NotFound();
        }
        if (trade.Status != TradeStatus.ReturnInProgress)
        {
            return Results.Conflict("Only trades in return progress can be marked complete.");
        }

        var now = DateTime.UtcNow;
        if (trade.RequesterId == userId)
        {
            trade.RequesterCompletedAt ??= now;
        }
        else
        {
            trade.OwnerCompletedAt ??= now;
        }

        if (trade.RequesterCompletedAt is not null && trade.OwnerCompletedAt is not null)
        {
            trade.Status = TradeStatus.Complete;
            foreach (var item in trade.Items)
            {
                item.Listing!.Status = ListingStatus.Complete;
            }
        }

        trade.UpdatedAt = now;
        await db.SaveChangesAsync();

        return Results.Ok(await PublishAsync(trade, hub));
    }

    // Adds a book to the reader's library as Currently reading, updating an existing entry if they already have it.
    private static async Task AddCurrentlyReadingAsync(BookExchangeContext db, string userId, int bookCatalogId, DateTime now)
    {
        // Check tracked entries first: the same book can be offered in several listings in one trade, and an
        // entry added earlier in this request isn't in the database yet.
        var entry = db.LibraryEntries.Local.FirstOrDefault(e => e.UserId == userId && e.BookCatalogId == bookCatalogId)
            ?? await db.LibraryEntries.FirstOrDefaultAsync(e => e.UserId == userId && e.BookCatalogId == bookCatalogId);
        if (entry is null)
        {
            // Received through a trade, so the user has it to read but doesn't own a copy.
            db.LibraryEntries.Add(new LibraryEntry
            {
                UserId = userId,
                BookCatalogId = bookCatalogId,
                Status = ShelfStatus.CurrentlyReading,
                OwnsCopy = false
            });
            return;
        }

        entry.Status = ShelfStatus.CurrentlyReading;
        entry.UpdatedAt = now;
    }


    // After a trade is declined, cancelled, or complete, the creator of each listing decides whether to keep it.
    // Declined/cancelled trades only prompt for on-the-fly listings. Complete trades prompt for every listing
    // the caller owns, because the books have come back to their owners.
    private static async Task<IResult> DecideOnTheFlyListing(
        int id,
        int listingId,
        DecideOnTheFlyListingDto dto,
        ClaimsPrincipal user,
        BookExchangeContext db,
        IHubContext<TradeHub> hub)
    {
        var userId = user.GetUserId();
        var trade = await FindParticipantTradeAsync(db, id, userId);
        if (trade is null)
        {
            return Results.NotFound();
        }
        if (trade.Status is not (TradeStatus.Declined or TradeStatus.Cancelled or TradeStatus.Complete))
        {
            return Results.Conflict("Listing decisions are only available after a trade is declined, cancelled, or complete.");
        }

        var item = trade.Items.FirstOrDefault(i => i.ListingId == listingId);
        if (item is null)
        {
            return Results.NotFound();
        }

        var listing = item.Listing!;
        if (listing.OwnerId != userId)
        {
            return Results.Forbid();
        }

        var needsDecision = trade.Status == TradeStatus.Complete
            ? listing.Status == ListingStatus.Complete
            : item.CreatedOnTheFly && listing.Status == ListingStatus.Private;
        if (!needsDecision)
        {
            return Results.Conflict("This listing has already been decided.");
        }

        listing.Status = dto.Keep ? ListingStatus.Available : ListingStatus.Removed;
        trade.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return Results.Ok(await PublishAsync(trade, hub));
    }

    private static async Task<IResult> ReportTrade(int id, ReportTradeDto dto, ClaimsPrincipal user, BookExchangeContext db)
    {
        var userId = user.GetUserId();
        var isParticipant = await db.Trades.AnyAsync(t =>
            t.Id == id && (t.RequesterId == userId || t.OwnerId == userId));
        if (!isParticipant)
        {
            return Results.NotFound();
        }

        var reason = dto.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            return Results.BadRequest("A reason is required.");
        }

        db.TradeReports.Add(new TradeReport { TradeId = id, ReporterId = userId, Reason = reason });
        await db.SaveChangesAsync();

        return Results.NoContent();
    }

    private static IQueryable<Trade> TradesWithDetails(BookExchangeContext db) =>
        db.Trades
            .Include(t => t.Items).ThenInclude(i => i.Listing).ThenInclude(l => l!.BookCatalog)
            .Include(t => t.Requester).ThenInclude(u => u!.Profile)
            .Include(t => t.Owner).ThenInclude(u => u!.Profile);

    private static Task<Trade?> LoadTradeAsync(BookExchangeContext db, int id) =>
        TradesWithDetails(db).FirstOrDefaultAsync(t => t.Id == id);

    private static Task<Trade?> FindParticipantTradeAsync(BookExchangeContext db, int id, string userId) =>
        TradesWithDetails(db).FirstOrDefaultAsync(t =>
            t.Id == id && (t.RequesterId == userId || t.OwnerId == userId));

    private static Task<bool> IsBlockedAsync(BookExchangeContext db, string userA, string userB) =>
        db.UserBlocks.AnyAsync(b =>
            (b.BlockerId == userA && b.BlockedId == userB) ||
            (b.BlockerId == userB && b.BlockedId == userA));

    // Pushes the latest trade state to both participants so their open views update live.
    public static async Task<TradeDetailsDto> PublishAsync(Trade trade, IHubContext<TradeHub> hub)
    {
        var dto = trade.ToDetailsDto();
        await hub.Clients.Group(TradeHub.UserGroup(trade.RequesterId)).SendAsync("TradeUpdated", dto);
        await hub.Clients.Group(TradeHub.UserGroup(trade.OwnerId)).SendAsync("TradeUpdated", dto);
        return dto;
    }
}
