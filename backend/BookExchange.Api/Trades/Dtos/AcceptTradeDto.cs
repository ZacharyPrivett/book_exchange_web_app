namespace BookExchange.Api.Trades.Dtos;

// The version of the meetup safety notice the user saw when accepting.
public record class AcceptTradeDto(string? SafetyVersion);
