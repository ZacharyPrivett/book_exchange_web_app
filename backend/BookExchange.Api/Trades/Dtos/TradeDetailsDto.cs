using BookExchange.Api.Books.Entities;
using BookExchange.Api.Trades.Entities;

namespace BookExchange.Api.Trades.Dtos;

public record class TradeDetailsDto(
    int Id,
    TradeStatus Status,
    string RequesterId,
    string OwnerId,
    string RequesterName,
    string OwnerName,
    bool IsReadOnly,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    DateTime? RequesterAcceptedAt,
    DateTime? OwnerAcceptedAt,
    DateTime? RequesterExchangedAt,
    DateTime? OwnerExchangedAt,
    DateTime? RequesterReadyToReturnAt,
    DateTime? OwnerReadyToReturnAt,
    DateTime? RequesterCompletedAt,
    DateTime? OwnerCompletedAt,
    string? ClosedReason,
    IReadOnlyList<TradeItemDto> Items
);

public record class TradeItemDto(
    int ListingId,
    string Title,
    string OwnerId,
    TradeItemSide Side,
    bool CreatedOnTheFly,
    ListingStatus ListingStatus,
    int BookCatalogId,
    string? CoverImageUrl
);
