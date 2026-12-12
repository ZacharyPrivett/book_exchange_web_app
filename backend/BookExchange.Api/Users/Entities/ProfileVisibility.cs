namespace BookExchange.Api.Users.Entities;

// Who can see a profile section. Values are stored in the database, so new values are appended only.
public enum ProfileVisibility
{
    Everyone = 0,
    OnlyMe = 1,
    Friends = 2
}
