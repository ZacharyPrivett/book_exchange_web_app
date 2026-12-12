using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Data;
using BookExchange.Api.Users.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace BookExchange.Api.Tests;

// One SQL Server container is shared by all tests. Each test gets its own database so tests don't see each other's rows.
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public async Task<BookExchangeContext> CreateContextAsync()
    {
        var connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"test_{Guid.NewGuid():N}"
        }.ConnectionString;

        var options = new DbContextOptionsBuilder<BookExchangeContext>()
            .UseSqlServer(connectionString)
            .Options;

        var context = new BookExchangeContext(options);
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    public static async Task<ApplicationUser> AddUserAsync(BookExchangeContext context, string name)
    {
        var user = new ApplicationUser { Id = name, UserName = name };
        context.Users.Add(user);
        context.UserProfiles.Add(new UserProfile
        {
            UserId = name,
            FirstName = name,
            LastName = "Tester",
            DisplayName = name
        });
        await context.SaveChangesAsync();
        return user;
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}
