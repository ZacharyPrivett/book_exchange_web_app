using BookExchange.Api.Data;
using BookExchange.Api.Users;
using BookExchange.Api.Users.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Tests.Users;

[Collection(SqlServerCollection.Name)]
public class FriendServiceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task AddFriendshipAsync_CreatesFriendshipsAndFollowsInBothDirections()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        var service = new FriendService(context);

        await service.AddFriendshipAsync("alice", "bob");
        await context.SaveChangesAsync();

        Assert.True(await service.AreFriendsAsync("alice", "bob"));
        Assert.True(await service.AreFriendsAsync("bob", "alice"));
        Assert.True(await context.UserFollows.AnyAsync(f => f.FollowerId == "alice" && f.FolloweeId == "bob"));
        Assert.True(await context.UserFollows.AnyAsync(f => f.FollowerId == "bob" && f.FolloweeId == "alice"));
    }

    [Fact]
    public async Task AddFriendshipAsync_DoesNotDuplicateExistingFollow()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        context.UserFollows.Add(new UserFollow { FollowerId = "alice", FolloweeId = "bob" });
        await context.SaveChangesAsync();
        var service = new FriendService(context);

        await service.AddFriendshipAsync("alice", "bob");
        await context.SaveChangesAsync();

        Assert.Equal(1, await context.UserFollows.CountAsync(f => f.FollowerId == "alice" && f.FolloweeId == "bob"));
        Assert.Equal(1, await context.UserFollows.CountAsync(f => f.FollowerId == "bob" && f.FolloweeId == "alice"));
    }

    [Fact]
    public async Task RemoveFriendshipAsync_RemovesFriendshipAndFollowsBothWays_ButKeepsUnrelatedFollows()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        await SqlServerFixture.AddUserAsync(context, "carol");
        var service = new FriendService(context);
        await service.AddFriendshipAsync("alice", "bob");
        context.UserFollows.Add(new UserFollow { FollowerId = "alice", FolloweeId = "carol" });
        await context.SaveChangesAsync();

        await service.RemoveFriendshipAsync("bob", "alice");
        await context.SaveChangesAsync();

        Assert.False(await service.AreFriendsAsync("alice", "bob"));
        Assert.False(await service.AreFriendsAsync("bob", "alice"));
        Assert.False(await context.UserFollows.AnyAsync(f => f.FollowerId == "alice" && f.FolloweeId == "bob"));
        Assert.False(await context.UserFollows.AnyAsync(f => f.FollowerId == "bob" && f.FolloweeId == "alice"));
        Assert.True(await context.UserFollows.AnyAsync(f => f.FollowerId == "alice" && f.FolloweeId == "carol"));
    }

    [Fact]
    public async Task RemovePendingRequestsAsync_RemovesRequestsInEitherDirection_ButKeepsUnrelatedRequests()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        await SqlServerFixture.AddUserAsync(context, "carol");
        context.FriendRequests.Add(new FriendRequest { RequesterId = "alice", RecipientId = "bob" });
        context.FriendRequests.Add(new FriendRequest { RequesterId = "bob", RecipientId = "alice" });
        context.FriendRequests.Add(new FriendRequest { RequesterId = "alice", RecipientId = "carol" });
        await context.SaveChangesAsync();
        var service = new FriendService(context);

        await service.RemovePendingRequestsAsync("alice", "bob");
        await context.SaveChangesAsync();

        Assert.False(await context.FriendRequests.AnyAsync(r => r.RecipientId == "bob" || r.RequesterId == "bob"));
        Assert.True(await context.FriendRequests.AnyAsync(r => r.RequesterId == "alice" && r.RecipientId == "carol"));
    }

    [Fact]
    public async Task GetMutualFriendsAsync_ReturnsOnlyFriendsSharedByBoth()
    {
        await using var context = await fixture.CreateContextAsync();
        await SqlServerFixture.AddUserAsync(context, "alice");
        await SqlServerFixture.AddUserAsync(context, "bob");
        await SqlServerFixture.AddUserAsync(context, "carol");
        await SqlServerFixture.AddUserAsync(context, "dave");
        var service = new FriendService(context);
        await service.AddFriendshipAsync("alice", "carol");
        await service.AddFriendshipAsync("bob", "carol");
        await service.AddFriendshipAsync("alice", "dave");
        await context.SaveChangesAsync();

        var mutual = await service.GetMutualFriendsAsync("alice", "bob");

        Assert.Equal(["carol"], mutual.Select(m => m.UserId));
    }
}

