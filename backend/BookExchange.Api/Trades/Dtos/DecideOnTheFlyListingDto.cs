using System.ComponentModel.DataAnnotations;

namespace BookExchange.Api.Trades.Dtos;

// Keep = true makes the on-the-fly listing Available again; false removes it.
public record class DecideOnTheFlyListingDto([Required] bool Keep);
