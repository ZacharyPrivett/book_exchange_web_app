using BookExchange.Api.Data;
using BookExchange.Api.Users.Dtos;
using BookExchange.Api.Users.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Users;

public class FriendService(BookExchangeContext context) : IFriendService
{
    public Task<bool> AreFriendsAsync(string userA, string userB) =>
        context.Friendships.AnyAsync(f => f.UserId == userA && f.FriendId == userB);

    public async Task AddFriendshipAsync(string userA, string userB)
    {
        context.Friendships.Add(new Friendship { UserId = userA, FriendId = userB });
        context.Friendships.Add(new Friendship { UserId = userB, FriendId = userA });

        var existingFollows = await context.UserFollows
            .Where(f => (f.FollowerId == userA && f.FolloweeId == userB) ||
                        (f.FollowerId == userB && f.FolloweeId == userA))
            .Select(f => new { f.FollowerId, f.FolloweeId })
            .ToListAsync();

        foreach (var (follower, followee) in new[] { (userA, userB), (userB, userA) })
        {
            if (!existingFollows.Any(f => f.FollowerId == follower && f.FolloweeId == followee))
            {
                context.UserFollows.Add(new UserFollow { FollowerId = follower, FolloweeId = followee });
            }
        }
    }

    public async Task RemoveFriendshipAsync(string userA, string userB)
    {
        var friendships = await context.Friendships
            .Where(f => (f.UserId == userA && f.FriendId == userB) ||
                        (f.UserId == userB && f.FriendId == userA))
            .ToListAsync();
        context.Friendships.RemoveRange(friendships);

        var follows = await context.UserFollows
            .Where(f => (f.FollowerId == userA && f.FolloweeId == userB) ||
                        (f.FollowerId == userB && f.FolloweeId == userA))
            .ToListAsync();
        context.UserFollows.RemoveRange(follows);
    }

    public async Task<List<UserSearchResultDto>> GetMutualFriendsAsync(string userA, string userB)
    {
        var mutualIds = await context.Friendships.AsNoTracking()
            .Where(f => f.UserId == userB &&
                        context.Friendships.Any(g => g.UserId == userA && g.FriendId == f.FriendId))
            .Select(f => f.FriendId)
            .ToListAsync();

        return await context.UserProfiles.AsNoTracking()
            .Where(p => mutualIds.Contains(p.UserId) && p.User!.IsActive)
            .OrderBy(p => p.DisplayName)
            .Select(p => new UserSearchResultDto(p.UserId, p.DisplayName, p.AvatarUrl))
            .ToListAsync();
    }

    public async Task RemovePendingRequestsAsync(string userA, string userB)
    {
        var requests = await context.FriendRequests
            .Where(r => (r.RequesterId == userA && r.RecipientId == userB) ||
                        (r.RequesterId == userB && r.RecipientId == userA))
            .ToListAsync();
        context.FriendRequests.RemoveRange(requests);
    }
}
