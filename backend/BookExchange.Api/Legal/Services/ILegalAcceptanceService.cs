using BookExchange.Api.Legal.Dtos;
using BookExchange.Api.Legal.Entities;

namespace BookExchange.Api.Legal;

public interface ILegalAcceptanceService
{
    // Records acceptance of the given Terms and Privacy versions and saves. A document the user already accepted at
    // that version is skipped. Callers validate the versions first (see LegalVersions.ValidateAcceptance).
    Task RecordAcceptanceAsync(string userId, string termsVersion, string privacyVersion, AcceptanceSource source);

    // What the user last accepted and whether they must accept the current documents before using the app.
    Task<LegalStatusDto> GetStatusAsync(string userId);
}
