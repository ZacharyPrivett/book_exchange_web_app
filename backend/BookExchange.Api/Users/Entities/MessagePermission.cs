namespace BookExchange.Api.Users.Entities;

// Who can start a direct message with the owner. Values are stored in the database, so new values are appended only.
public enum MessagePermission
{
    Friends = 0,
    Everyone = 1,
    Nobody = 2
}
