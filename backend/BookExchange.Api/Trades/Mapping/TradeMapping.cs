using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Trades.Dtos;
using BookExchange.Api.Trades.Entities;

namespace BookExchange.Api.Trades.Mapping;

public static class TradeMapping
{
    // Requires Items -> Listing -> BookCatalog and Requester/Owner -> Profile to be loaded.
    public static TradeDetailsDto ToDetailsDto(this Trade trade) => new(
        trade.Id,
        trade.Status,
        trade.RequesterId,
        trade.OwnerId,
        DisplayNameOf(trade.Requester),
        DisplayNameOf(trade.Owner),
        IsReadOnly: trade.Status is TradeStatus.Complete or TradeStatus.Declined or TradeStatus.Cancelled,
        trade.CreatedAt,
        trade.UpdatedAt,
        trade.RequesterAcceptedAt,
        trade.OwnerAcceptedAt,
        trade.RequesterExchangedAt,
        trade.OwnerExchangedAt,
        trade.RequesterReadyToReturnAt,
        trade.OwnerReadyToReturnAt,
        trade.RequesterCompletedAt,
        trade.OwnerCompletedAt,
        trade.ClosedReason,
        trade.Items
            .OrderBy(i => i.Side)
            .Select(i => new TradeItemDto(
                i.ListingId,
                i.Listing!.BookCatalog!.Title,
                i.Listing.OwnerId,
                i.Side,
                i.CreatedOnTheFly,
                i.Listing.Status,
                i.Listing.BookCatalogId,
                i.Listing.BookCatalog.CoverImageUrl))
            .ToList());

    private static string DisplayNameOf(ApplicationUser? user) =>
        user?.Profile?.DisplayName ?? user?.UserName ?? "Unknown";

    public static TradeMessageDto ToDto(this TradeMessage message, string senderName) => new(
        message.Id,
        message.TradeId,
        message.SenderId,
        senderName,
        message.Body,
        message.SentAt);
}
