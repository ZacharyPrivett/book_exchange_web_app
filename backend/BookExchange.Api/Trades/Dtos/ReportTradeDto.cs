using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Trades.Dtos;

public record class ReportTradeDto([Required, MaxLength(1000)] string Reason);
