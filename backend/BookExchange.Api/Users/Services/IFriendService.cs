using BookExchange.Api.Users.Dtos;

namespace BookExchange.Api.Users;

public interface IFriendService
{
    Task<bool> AreFriendsAsync(string userA, string userB);

    // Adds both friendship rows and both follows. Callers must check for blocks and existing friendships first.
    Task AddFriendshipAsync(string userA, string userB);

    // Removes the friendship and the follows between the two users (per the unfriend rule).
    Task RemoveFriendshipAsync(string userA, string userB);

    // Users who are friends with both userA and userB.
    Task<List<UserSearchResultDto>> GetMutualFriendsAsync(string userA, string userB);

    // Removes pending friend requests in either direction.
    Task RemovePendingRequestsAsync(string userA, string userB);
}
