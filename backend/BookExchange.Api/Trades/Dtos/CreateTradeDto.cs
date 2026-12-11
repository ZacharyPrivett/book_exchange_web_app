using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Trades.Dtos;

// Requests a trade on one of another user's listings. OfferedListingIds are the requester's
// existing Available listings; NewBooks are created on the fly as Private listings inside the trade.
public record class CreateTradeDto(
    [Required] int ListingId,
    List<int>? OfferedListingIds,
    List<NewTradeBookDto>? NewBooks
);
