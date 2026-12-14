namespace BookExchange.Api.Legal;

// The document versions users must accept right now. Keep these in step with utils/legal.ts in the frontend,
// and bump one when the matching document changes so everyone has to accept it again.
public static class LegalVersions
{
    public const string Terms = "1.2";
    public const string Privacy = "1.2";
    public const string TradeSafety = "1.0";

    // Returns an error message when either version isn't the current one (the user saw an outdated page), otherwise null.
    public static string? ValidateAcceptance(string? termsVersion, string? privacyVersion)
    {
        if (termsVersion != Terms || privacyVersion != Privacy)
        {
            return "The Terms of Service or Privacy Policy changed. Refresh the page and review them again.";
        }

        return null;
    }

    public static string? ValidateTradeSafety(string? safetyVersion) =>
        safetyVersion == TradeSafety
            ? null
            : "The trade safety notice changed. Refresh the page and review it again.";
}
