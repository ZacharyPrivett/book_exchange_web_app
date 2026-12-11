namespace BookExchange.Api.Trades.Dtos;

// Adds books to a pending request. Same rules as CreateTradeDto for the offered side.
public record class AddTradeItemsDto(
    List<int>? OfferedListingIds,
    List<NewTradeBookDto>? NewBooks
);
