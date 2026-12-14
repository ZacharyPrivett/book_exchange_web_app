namespace BookExchange.Api.Users.Dtos;

public record class UserSearchResultDto(
    string UserId,
    string DisplayName,
    string? AvatarUrl
);
