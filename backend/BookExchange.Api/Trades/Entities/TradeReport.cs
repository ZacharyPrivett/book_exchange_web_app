using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Trades.Entities;

public class TradeReport
{
    public int Id { get; set; }

    public int TradeId { get; set; }
    public Trade? Trade { get; set; }

    public required string ReporterId { get; set; }
    public ApplicationUser? Reporter { get; set; }

    public required string Reason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
