namespace BookExchange.Api.Legal.Entities;

// Where the user accepted. Stored as ints. Append new values; never renumber.
public enum AcceptanceSource
{
    Signup,
    FinishSetup,
    ReAccept
}
