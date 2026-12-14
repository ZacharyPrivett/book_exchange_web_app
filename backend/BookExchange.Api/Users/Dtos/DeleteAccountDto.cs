namespace BookExchange.Api.Users.Dtos;

// Accounts with a password confirm with it. Google/Microsoft-only accounts confirm by typing DELETE.
public record DeleteAccountDto(string? Password, string? Confirmation);
