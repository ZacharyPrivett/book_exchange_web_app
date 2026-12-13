using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Data;
using BookExchange.Api.Users;
using BookExchange.Api.Users.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BookExchange.Api.Tests.Users;

[Collection(SqlServerCollection.Name)]
public class AccountDeletionTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task DeleteAccountAsync_ScrubsPersonalDataAndDisablesAccount_ButKeepsOtherUsers()
    {
        await using var context = await fixture.CreateContextAsync();
        var alice = await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        alice.Email = "alice@example.com";
        var aliceProfile = await context.UserProfiles.SingleAsync(p => p.UserId == "alice");
        aliceProfile.PhoneNumber = "704-555-0100";
        aliceProfile.Age = "30";
        aliceProfile.Bio = "Loves mysteries";
        await context.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(context);
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<BookExchangeContext>();
        var userManager = services.BuildServiceProvider().GetRequiredService<UserManager<ApplicationUser>>();
        await new FriendService(context).AddFriendshipAsync("alice", "bob");
        await context.SaveChangesAsync();

        await new AccountDeletionService(context, userManager).DeleteAccountAsync(alice);

        var deleted = await context.Users.SingleAsync(u => u.Id == "alice");
        Assert.False(deleted.IsActive);
        Assert.NotNull(deleted.DeletedAt);
        Assert.Null(deleted.Email);

        var scrubbed = await context.UserProfiles.SingleAsync(p => p.UserId == "alice");
        Assert.Equal("Deleted", scrubbed.FirstName);
        Assert.StartsWith("deleted-", scrubbed.DisplayName);
        Assert.Null(scrubbed.PhoneNumber);
        Assert.Null(scrubbed.Age);
        Assert.Null(scrubbed.Bio);

        Assert.False(await context.Friendships.AnyAsync(f => f.UserId == "alice" || f.FriendId == "alice"));

        var bob = await context.UserProfiles.SingleAsync(p => p.UserId == "bob");
        Assert.Equal("bob", bob.DisplayName);
    }
}
