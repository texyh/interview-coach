using AIPA.Domain.Enums;
using AIPA.Domain.Interviews.Entities;
using AIPA.Domain.Interviews.Enums;
using AIPA.Domain.Users.Entities;
using AIPA.Domain.ValueObjects;
using AIPA.Infrastructure.Persistence.Repositories;
using AIPA.Infrastructure.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AIPA.Infrastructure.Tests.Integration;

[CollectionDefinition("PostgreSqlCollection")]
public class PostgreSqlCollection : ICollectionFixture<PostgreSqlFixture>
{
}

[Collection("PostgreSqlCollection")]
public class DatabaseIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private ApplicationDbContext _context = null!;

    public DatabaseIntegrationTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options;

        _context = new ApplicationDbContext(options);
        // Apply all migrations
        await _context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
    }

    [Fact]
    public async Task Migrations_ApplyCleanly()
    {
        var pendingMigrations = await _context.Database.GetPendingMigrationsAsync();
        Assert.Empty(pendingMigrations);
    }

    [Fact]
    public async Task InterviewSession_SavesAndReloads_WithEnumsStoredAsStrings()
    {
        var email = Email.Create($"test-{Guid.NewGuid():N}@example.com");
        var fullName = FullName.Create("Test", "Candidate");
        var user = User.Create(email, fullName);

        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        var session = InterviewSession.Create(
            user,
            "Senior Backend Engineer Technical Screen",
            "Deep dive into system design and .NET internals.",
            DateTime.UtcNow.AddDays(2),
            TimeSpan.FromHours(1),
            InterviewType.Technical,
            DifficultyLevel.Advanced);

        _context.InterviewSessions.Add(session);
        await _context.SaveChangesAsync();

        // Reload using a fresh context
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options;

        await using var freshContext = new ApplicationDbContext(options);
        var loaded = await freshContext.InterviewSessions
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.Id == session.Id);

        Assert.NotNull(loaded);
        Assert.Equal("Senior Backend Engineer Technical Screen", loaded.Title);
        Assert.Equal(InterviewType.Technical, loaded.Type);
        Assert.Equal(DifficultyLevel.Advanced, loaded.Difficulty);
        Assert.Equal(InterviewSessionStatus.Scheduled, loaded.Status);
        Assert.Equal(InterviewSessionState.NotStarted, loaded.CurrentState);

        // Verify enum raw string values in raw SQL
        var rawStatus = await freshContext.Database
            .SqlQueryRaw<string>($"SELECT \"Status\" as \"Value\" FROM \"InterviewSessions\" WHERE \"Id\" = '{session.Id.Value}'")
            .FirstOrDefaultAsync();

        Assert.Equal("Scheduled", rawStatus);
    }

    [Fact]
    public async Task ForeignKeyConstraint_IsEnforced_WhenUserDoesNotExist()
    {
        var nonExistentUserId = Guid.NewGuid();

        // Attempting to insert a row directly violating FK constraint
        var sql = $@"
            INSERT INTO ""InterviewSessions"" 
            (""Id"", ""UserId"", ""Title"", ""ScheduledAt"", ""Duration"", ""Type"", ""Difficulty"", ""Status"", ""CurrentState"", ""CreatedAt"")
            VALUES 
            ('{Guid.NewGuid()}', '{nonExistentUserId}', 'Invalid Session', NOW(), '01:00:00', 'Technical', 'Medium', 'Scheduled', 'NotStarted', NOW());";

        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await _context.Database.ExecuteSqlRawAsync(sql);
        });
    }

    [Fact]
    public async Task InterviewSessionRepository_WorksCorrectly()
    {
        var email = Email.Create($"repo-test-{Guid.NewGuid():N}@example.com");
        var fullName = FullName.Create("Repo", "Tester");
        var user = User.Create(email, fullName);

        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        var session = InterviewSession.Create(
            user,
            "Repository Integration Check",
            "Verifying repository methods work against real PostgreSQL.",
            DateTime.UtcNow.AddDays(1),
            TimeSpan.FromMinutes(45),
            InterviewType.Behavioral,
            DifficultyLevel.Intermediate);

        var repo = new InterviewSessionRepository(_context);
        await repo.AddAsync(session);
        await _context.SaveChangesAsync();

        var fetched = await repo.GetByIdAsync(session.Id);
        Assert.NotNull(fetched);
        Assert.Equal(session.Title, fetched.Title);
        Assert.Equal(user.Id, fetched.User.Id);

        var userSessions = await repo.GetByUserIdAsync(user.Id);
        Assert.Contains(userSessions, s => s.Id == session.Id);
    }
}
