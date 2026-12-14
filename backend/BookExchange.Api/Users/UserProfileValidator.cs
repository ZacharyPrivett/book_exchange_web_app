namespace BookExchange.Api.Users;

public static class UserProfileValidator
{
    // Returns an error message when the age is not a whole number from 18 to 120, otherwise null.
    public static string? ValidateAdultAge(string? age)
    {
        if (!int.TryParse(age?.Trim(), out var years) || years < 18 || years > 120)
        {
            return "You must be at least 18 years old to use QC Book Trader";
        }

        return null;
    }
}
