using BookExchange.Api.Data;
using BookExchange.Api.Legal.Dtos;
using BookExchange.Api.Legal.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Legal;

public class LegalAcceptanceService(BookExchangeContext context) : ILegalAcceptanceService
{
    public async Task RecordAcceptanceAsync(string userId, string termsVersion, string privacyVersion, AcceptanceSource source)
    {
        var existing = await context.UserLegalAcceptances.AsNoTracking()
            .Where(a => a.UserId == userId)
            .ToListAsync();
        var now = DateTime.UtcNow;

        void Add(LegalDocumentType type, string version)
        {
            if (existing.Any(a => a.DocumentType == type && a.Version == version))
            {
                return;
            }

            context.UserLegalAcceptances.Add(new UserLegalAcceptance
            {
                UserId = userId,
                DocumentType = type,
                Version = version,
                AcceptedAt = now,
                Source = source
            });
        }

        Add(LegalDocumentType.Terms, termsVersion);
        Add(LegalDocumentType.Privacy, privacyVersion);
        await context.SaveChangesAsync();
    }

    public async Task<LegalStatusDto> GetStatusAsync(string userId)
    {
        var rows = await context.UserLegalAcceptances.AsNoTracking()
            .Where(a => a.UserId == userId)
            .ToListAsync();

        string? Latest(LegalDocumentType type) => rows
            .Where(a => a.DocumentType == type)
            .OrderByDescending(a => a.AcceptedAt).ThenByDescending(a => a.Id)
            .Select(a => a.Version)
            .FirstOrDefault();

        bool HasAcceptedCurrent(LegalDocumentType type, string current) =>
            rows.Any(a => a.DocumentType == type && a.Version == current);

        var needsAcceptance =
            !HasAcceptedCurrent(LegalDocumentType.Terms, LegalVersions.Terms) ||
            !HasAcceptedCurrent(LegalDocumentType.Privacy, LegalVersions.Privacy);

        return new LegalStatusDto(
            LegalVersions.Terms,
            LegalVersions.Privacy,
            Latest(LegalDocumentType.Terms),
            Latest(LegalDocumentType.Privacy),
            needsAcceptance);
    }
}
