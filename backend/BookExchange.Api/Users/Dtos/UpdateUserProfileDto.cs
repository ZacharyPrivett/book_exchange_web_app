namespace BookExchange.Api.Users.Dtos;

public record UpdateUserProfileDto(
    string FirstName,
    string LastName,
    string DisplayName,
    string? PhoneNumber,
    string? AvatarUrl,
    string? Age
);
