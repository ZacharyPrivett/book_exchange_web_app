using BookExchange.Api.Users.Entities;

namespace BookExchange.Api.Users.Dtos;

// UserId is the other person in the request (the requester for incoming, the recipient for outgoing).
public record class FriendRequestDto(
    int Id,
    string UserId,
    string DisplayName,
    string? AvatarUrl,
    DateTime CreatedAt
);

public record class FriendRequestsDto(
    List<FriendRequestDto> Incoming,
    List<FriendRequestDto> Outgoing
);

// Relationship fields added to PublicUserProfileDto for the viewer.
// CanMessage is true when the viewer is allowed to start a direct message with this user.
public record class ProfileRelationshipDto(
    FriendStatus FriendStatus,
    int? FriendRequestId,
    bool IsFollowing,
    bool FollowsYou,
    bool CanMessage
);
