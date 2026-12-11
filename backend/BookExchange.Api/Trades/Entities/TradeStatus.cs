namespace BookExchange.Api.Trades.Entities;

public enum TradeStatus
{
    Requested = 0,
    Accepted = 1,
    Exchanged = 2,
    Complete = 3,
    Declined = 4,
    Cancelled = 5,
    ReturnInProgress = 6
}
