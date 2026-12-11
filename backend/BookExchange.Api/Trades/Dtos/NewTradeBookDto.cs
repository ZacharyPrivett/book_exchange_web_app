using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Trades.Dtos;

public record class NewTradeBookDto(
    [Required] int CatalogId,
    [Required] int ConditionId,
    string? Notes
);
