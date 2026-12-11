using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Trades.Entities;

public class TradeMessage
{
    public int Id { get; set; }

    public int TradeId { get; set; }
    public Trade? Trade { get; set; }

    public required string SenderId { get; set; }
    public ApplicationUser? Sender { get; set; }

    public required string Body { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
