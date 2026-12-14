namespace BookExchange.Api.Users.Entities;

// The viewer's friendship state with another user.
public enum FriendStatus
{
    None = 0,
    OutgoingRequest = 1,
    IncomingRequest = 2,
    Friends = 3
}
