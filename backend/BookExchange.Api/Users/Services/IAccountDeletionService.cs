using BookExchange.Api.Auth.Entities;

namespace BookExchange.Api.Users;

public interface IAccountDeletionService
{
    // Erases the user's personal data and social connections and disables the login. Saves its own changes.
    Task DeleteAccountAsync(ApplicationUser user);
}
