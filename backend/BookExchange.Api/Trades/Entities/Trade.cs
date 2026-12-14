using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Trades.Entities;

// One trade window between a requester and a listing owner. It stays in the database
// after it ends so the chat and item history remain available as a record.
public class Trade
{
    public int Id { get; set; }

    public required string RequesterId { get; set; }
    public ApplicationUser? Requester { get; set; }

    public required string OwnerId { get; set; }
    public ApplicationUser? Owner { get; set; }

    public TradeStatus Status { get; set; } = TradeStatus.Requested;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Shown to participants when the system closes the trade (for example, the book was taken by another trade).
    public string? ClosedReason { get; set; }

    // Each party's sign-off at each step. Accepting can happen in either order, and a change to the
    // requested books clears both acceptances.
    public DateTime? RequesterAcceptedAt { get; set; }
    public DateTime? OwnerAcceptedAt { get; set; }

    // The trade safety notice version each party saw when they accepted (see LegalVersions.TradeSafety).
    public string? RequesterSafetyVersion { get; set; }
    public string? OwnerSafetyVersion { get; set; }
    public DateTime? RequesterExchangedAt { get; set; }
    public DateTime? OwnerExchangedAt { get; set; }
    public DateTime? RequesterReadyToReturnAt { get; set; }
    public DateTime? OwnerReadyToReturnAt { get; set; }
    public DateTime? RequesterCompletedAt { get; set; }
    public DateTime? OwnerCompletedAt { get; set; }

    public ICollection<TradeItem> Items { get; set; } = new List<TradeItem>();
    public ICollection<TradeMessage> Messages { get; set; } = new List<TradeMessage>();
}
