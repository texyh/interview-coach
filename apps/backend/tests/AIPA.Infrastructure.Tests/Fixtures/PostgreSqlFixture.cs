using DotNet.Testcontainers.Builders;
using Testcontainers.PostgreSql;
using Xunit;

namespace AIPA.Infrastructure.Tests.Fixtures;

public class PostgreSqlFixture : IAsyncLifetime
{
    public PostgreSqlContainer Container { get; } = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("aipa_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(5432))
        .Build();

    public string ConnectionString => 
        Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING") ?? Container.GetConnectionString();

    public async Task InitializeAsync()
    {
        // If an external connection string (like a CI service container) is provided, use it directly
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING")))
        {
            return;
        }

        await Container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING")))
        {
            return;
        }

        await Container.DisposeAsync();
    }
}
