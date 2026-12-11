using BookExchange.Api.Books.Entities;

namespace BookExchange.Api.Trades.Entities;

public class TradeItem
{
    public int Id { get; set; }

    public int TradeId { get; set; }
    public Trade? Trade { get; set; }

    public int ListingId { get; set; }
    public Listing? Listing { get; set; }

    public TradeItemSide Side { get; set; }

    // True when the listing was created inside the trade window. Its creator is later asked
    // to keep or cancel it if the trade ends without an exchange.
    public bool CreatedOnTheFly { get; set; }
}
