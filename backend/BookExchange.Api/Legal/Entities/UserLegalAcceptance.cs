using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Legal.Entities;

// Append-only record that a user accepted one version of a legal document. Rows are never updated or
// deleted, so the history shows which version each person agreed to and when.
public class UserLegalAcceptance
{
    public int Id { get; set; }

    public required string UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public LegalDocumentType DocumentType { get; set; }
    public required string Version { get; set; }
    public DateTime AcceptedAt { get; set; } = DateTime.UtcNow;
    public AcceptanceSource Source { get; set; }
}
