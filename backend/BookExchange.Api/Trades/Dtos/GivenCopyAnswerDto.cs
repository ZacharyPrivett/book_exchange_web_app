using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Trades.Dtos;

// The caller's answer for one book they are giving away: whether they still own another copy of it.
public record class GivenCopyAnswerDto([Required] int ListingId, bool StillOwnsCopy);
