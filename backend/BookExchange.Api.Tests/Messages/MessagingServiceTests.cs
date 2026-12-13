using BookExchange.Api.Data;
using BookExchange.Api.Messages;
using BookExchange.Api.Users;
using BookExchange.Api.Users.Entities;

namespace BookExchange.Api.Tests.Messages;

[Collection(SqlServerCollection.Name)]
public class MessagingServiceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task CanMessageAsync_DefaultPermission_AllowsOnlyFriends()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        await SqlServerFixture.AddUserAsync(context, "carol");
        var friends = new FriendService(context);
        await friends.AddFriendshipAsync("alice", "bob");
        await context.SaveChangesAsync();
        var messaging = new MessagingService(context, friends, new UserPrivacyService(context));

        Assert.True(await messaging.CanMessageAsync("alice", "bob"));
        Assert.False(await messaging.CanMessageAsync("alice", "carol"));
    }

    [Fact]
    public async Task CanMessageAsync_EveryonePermission_AllowsNonFriends()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "carol");
        context.UserPrivacySettings.Add(new UserPrivacySettings
        {
            UserId = "carol",
            MessagePermission = MessagePermission.Everyone
        });
        await context.SaveChangesAsync();
        var messaging = new MessagingService(context, new FriendService(context), new UserPrivacyService(context));

        Assert.True(await messaging.CanMessageAsync("alice", "carol"));
    }

    [Fact]
    public async Task CanMessageAsync_NobodyPermission_BlocksFriendsToo()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        var friends = new FriendService(context);
        await friends.AddFriendshipAsync("alice", "bob");
        context.UserPrivacySettings.Add(new UserPrivacySettings
        {
            UserId = "bob",
            MessagePermission = MessagePermission.Nobody
        });
        await context.SaveChangesAsync();
        var messaging = new MessagingService(context, friends, new UserPrivacyService(context));

        Assert.False(await messaging.CanMessageAsync("alice", "bob"));
    }

    [Fact]
    public async Task CanMessageAsync_BlockedEitherWay_ReturnsFalseEvenForEveryone()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        context.UserPrivacySettings.Add(new UserPrivacySettings
        {
            UserId = "bob",
            MessagePermission = MessagePermission.Everyone
        });
        context.UserBlocks.Add(new UserBlock { BlockerId = "bob", BlockedId = "alice" });
        await context.SaveChangesAsync();
        var messaging = new MessagingService(context, new FriendService(context), new UserPrivacyService(context));

        Assert.False(await messaging.CanMessageAsync("alice", "bob"));
    }
}
