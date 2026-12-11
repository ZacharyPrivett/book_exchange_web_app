namespace BookExchange.Api.Trades.Entities;

// Requested = the owner's book the requester wants. Offered = the requester's book(s) going the other way.
public enum TradeItemSide
{
    Requested = 0,
    Offered = 1
}
