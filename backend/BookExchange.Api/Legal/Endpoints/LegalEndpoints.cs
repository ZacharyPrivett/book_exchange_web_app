using BookExchange.Api.Books.Extensions;
using BookExchange.Api.Legal.Dtos;
using BookExchange.Api.Legal.Entities;
using System.Security.Claims;

namespace BookExchange.Api.Legal.Endpoints;

public static class LegalEndpoints
{
    public static void MapLegalEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("legal")
            .WithTags("Legal")
            .RequireAuthorization();

        // Whether the caller has accepted the current Terms and Privacy Policy. The app gates on NeedsAcceptance.
        group.MapGet("status", GetStatus)
            .WithName("GetLegalStatus")
            .Produces<LegalStatusDto>(StatusCodes.Status200OK);

        // Records acceptance of the current versions (finishing OAuth setup, or re-accepting after a version change).
        group.MapPost("accept", Accept)
            .WithName("AcceptLegalDocuments")
            .Produces<LegalStatusDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> GetStatus(ClaimsPrincipal claimsPrincipal, ILegalAcceptanceService legalService) =>
        Results.Ok(await legalService.GetStatusAsync(claimsPrincipal.GetUserId()));

    private static async Task<IResult> Accept(
        AcceptLegalDto dto,
        ClaimsPrincipal claimsPrincipal,
        ILegalAcceptanceService legalService)
    {
        var versionError = LegalVersions.ValidateAcceptance(dto.TermsVersion, dto.PrivacyVersion);
        if (versionError != null)
        {
            return Results.BadRequest(new { message = versionError });
        }

        var source = dto.Source ?? AcceptanceSource.ReAccept;
        if (!Enum.IsDefined(source) || source == AcceptanceSource.Signup)
        {
            return Results.BadRequest(new { message = "Source must be FinishSetup or ReAccept." });
        }

        var userId = claimsPrincipal.GetUserId();
        await legalService.RecordAcceptanceAsync(userId, dto.TermsVersion!, dto.PrivacyVersion!, source);
        return Results.Ok(await legalService.GetStatusAsync(userId));
    }
}
