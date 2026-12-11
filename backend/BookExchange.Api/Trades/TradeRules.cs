using BookExchange.Api.Books.Entities;
using BookExchange.Api.Data;
using BookExchange.Api.Trades.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Trades;

public static class TradeRules
{
    public const string BookNoLongerAvailableReason =
        "The user has accepted another trade or no longer has the book listed for trading.";

    public const string UserBlockedReason =
        "This request was closed because one of the users was blocked.";

    // Accepting a trade locks its books, so other open requests that touch those books are declined.
    public static async Task<List<Trade>> DeclineConflictingRequestsAsync(BookExchangeContext db, Trade accepted)
    {
        var listingIds = accepted.Items.Select(i => i.ListingId).ToList();
        var conflicts = await TradesWithListings(db)
            .Where(t => t.Id != accepted.Id &&
                        t.Status == TradeStatus.Requested &&
                        t.Items.Any(i => listingIds.Contains(i.ListingId)))
            .ToListAsync();

        var now = DateTime.UtcNow;
        foreach (var trade in conflicts)
        {
            trade.Status = TradeStatus.Declined;
            trade.ClosedReason = BookNoLongerAvailableReason;
            trade.UpdatedAt = now;
        }

        return conflicts;
    }

    // Returns a trade's books to their owners. On-the-fly listings go back to Private so their creator can decide.
    public static void ReleaseBooks(Trade trade)
    {
        foreach (var item in trade.Items)
        {
            item.Listing!.Status = item.CreatedOnTheFly ? ListingStatus.Private : ListingStatus.Available;
        }
    }

    // Blocking cancels pending requests and accepted trades that haven't been completed yet,
    // since the books haven't changed hands. Completed trades stay open as records.
    public static async Task<List<Trade>> CancelUnfinishedTradesBetweenAsync(BookExchangeContext db, string userA, string userB)
    {
        var trades = await TradesWithListings(db)
            .Where(t => (t.Status == TradeStatus.Requested || t.Status == TradeStatus.Accepted) &&
                        ((t.RequesterId == userA && t.OwnerId == userB) ||
                         (t.RequesterId == userB && t.OwnerId == userA)))
            .ToListAsync();

        var now = DateTime.UtcNow;
        foreach (var trade in trades)
        {
            if (trade.Status == TradeStatus.Accepted)
            {
                ReleaseBooks(trade);
            }

            trade.Status = TradeStatus.Cancelled;
            trade.ClosedReason = UserBlockedReason;
            trade.UpdatedAt = now;
        }

        return trades;
    }

    private static IQueryable<Trade> TradesWithListings(BookExchangeContext db) =>
        db.Trades
            .Include(t => t.Items).ThenInclude(i => i.Listing).ThenInclude(l => l!.BookCatalog)
            .Include(t => t.Requester).ThenInclude(u => u!.Profile)
            .Include(t => t.Owner).ThenInclude(u => u!.Profile);
}
