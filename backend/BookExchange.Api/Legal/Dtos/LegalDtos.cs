using BookExchange.Api.Legal.Entities;

namespace BookExchange.Api.Legal.Dtos;

// Accepted versions are the user's most recent acceptance of each document (null when they never accepted it).
public record class LegalStatusDto(
    string CurrentTermsVersion,
    string CurrentPrivacyVersion,
    string? AcceptedTermsVersion,
    string? AcceptedPrivacyVersion,
    bool NeedsAcceptance
);

// Source is FinishSetup or ReAccept. Signup acceptance is recorded by registering.
public record class AcceptLegalDto(
    string? TermsVersion,
    string? PrivacyVersion,
    AcceptanceSource? Source
);
