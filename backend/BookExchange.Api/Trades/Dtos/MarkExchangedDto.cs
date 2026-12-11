using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Trades.Dtos;

// Sent when a participant marks the trade exchanged. Must answer for every book the caller is giving away.
public record class MarkExchangedDto([Required] IReadOnlyList<GivenCopyAnswerDto> Copies);
