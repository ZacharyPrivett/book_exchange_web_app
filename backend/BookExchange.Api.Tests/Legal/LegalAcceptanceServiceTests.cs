using BookExchange.Api.Legal;
using BookExchange.Api.Legal.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Tests.Legal;

[Collection(SqlServerCollection.Name)]
public class LegalAcceptanceServiceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task GetStatusAsync_UserWithNoAcceptances_NeedsAcceptance()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");

        var status = await new LegalAcceptanceService(context).GetStatusAsync("alice");

        Assert.True(status.NeedsAcceptance);
        Assert.Null(status.AcceptedTermsVersion);
        Assert.Null(status.AcceptedPrivacyVersion);
        Assert.Equal(LegalVersions.Terms, status.CurrentTermsVersion);
    }

    [Fact]
    public async Task RecordAcceptanceAsync_StoresTermsAndPrivacySeparately_AndSkipsRepeats()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        var service = new LegalAcceptanceService(context);

        await service.RecordAcceptanceAsync("alice", LegalVersions.Terms, LegalVersions.Privacy, AcceptanceSource.Signup);
        await service.RecordAcceptanceAsync("alice", LegalVersions.Terms, LegalVersions.Privacy, AcceptanceSource.ReAccept);

        var rows = await context.UserLegalAcceptances.Where(a => a.UserId == "alice").ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, a => a.DocumentType == LegalDocumentType.Terms && a.Version == LegalVersions.Terms);
        Assert.Contains(rows, a => a.DocumentType == LegalDocumentType.Privacy && a.Version == LegalVersions.Privacy);
        Assert.All(rows, a => Assert.Equal(AcceptanceSource.Signup, a.Source));
        Assert.False((await service.GetStatusAsync("alice")).NeedsAcceptance);
    }

    [Fact]
    public async Task GetStatusAsync_OutdatedVersionOfEitherDocument_NeedsAcceptanceAgain()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        // Alice accepted the current Terms but an older Privacy Policy. Bob accepted older versions of both.
        context.UserLegalAcceptances.AddRange(
            new UserLegalAcceptance { UserId = "alice", DocumentType = LegalDocumentType.Terms, Version = LegalVersions.Terms },
            new UserLegalAcceptance { UserId = "alice", DocumentType = LegalDocumentType.Privacy, Version = "0.9" },
            new UserLegalAcceptance { UserId = "bob", DocumentType = LegalDocumentType.Terms, Version = "0.9" },
            new UserLegalAcceptance { UserId = "bob", DocumentType = LegalDocumentType.Privacy, Version = "0.9" });
        await context.SaveChangesAsync();
        var service = new LegalAcceptanceService(context);

        var alice = await service.GetStatusAsync("alice");
        Assert.True(alice.NeedsAcceptance);
        Assert.Equal("0.9", alice.AcceptedPrivacyVersion);
        Assert.True((await service.GetStatusAsync("bob")).NeedsAcceptance);

        // Accepting adds new rows and keeps the old ones as history.
        await service.RecordAcceptanceAsync("bob", LegalVersions.Terms, LegalVersions.Privacy, AcceptanceSource.ReAccept);

        var bob = await service.GetStatusAsync("bob");
        Assert.False(bob.NeedsAcceptance);
        Assert.Equal(LegalVersions.Terms, bob.AcceptedTermsVersion);
        Assert.Equal(4, await context.UserLegalAcceptances.CountAsync(a => a.UserId == "bob"));
    }

    [Theory]
    [InlineData(LegalVersions.Terms, LegalVersions.Privacy, true)]
    [InlineData("0.9", LegalVersions.Privacy, false)]
    [InlineData(LegalVersions.Terms, null, false)]
    public void ValidateAcceptance_OnlyAcceptsTheCurrentVersions(string? terms, string? privacy, bool valid)
    {
        Assert.Equal(valid, LegalVersions.ValidateAcceptance(terms, privacy) is null);
    }
}
