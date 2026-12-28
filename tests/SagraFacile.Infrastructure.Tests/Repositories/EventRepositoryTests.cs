using Microsoft.EntityFrameworkCore;
using SagraFacile.Domain.Features.Events;
using SagraFacile.Infrastructure.Repositories;
using SagraFacile.Infrastructure.Tests;

namespace SagraFacile.Infrastructure.Tests.Repositories;

public class EventRepositoryTests
{
    [Fact]
    public async Task AddAsync_ThenGetById_ReturnsEvent()
    {
        // Arrange
        using var factory = new TestDbContextFactory();
        await using var repo = new EventRepository(factory);
        var ev = new Event { Name = "Sagra 2026", Description = "Test", Date = DateTime.UtcNow, Currency = "EUR", CurrencySymbol = "€" };

        // Act
        await repo.AddAsync(ev, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        var found = await repo.GetByIdAsync(ev.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(found);
        Assert.Equal("Sagra 2026", found!.Name);
    }

    [Fact]
    public async Task GetAllOrderedByDateDesc_ReturnsMostRecentFirst()
    {
        // Arrange
        using var factory = new TestDbContextFactory();
        await using var repo = new EventRepository(factory);

        await repo.AddAsync(new Event { Name = "Old", Date = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), Currency = "EUR", CurrencySymbol = "€" }, CancellationToken.None);
        await repo.AddAsync(new Event { Name = "New", Date = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), Currency = "EUR", CurrencySymbol = "€" }, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        // Act
        var events = await repo.GetAllOrderedByDateDescAsync(CancellationToken.None);

        // Assert — seeded events are also present; check ordering among the two added ones
        var added = events.Where(e => e.Name is "Old" or "New").ToList();
        Assert.Equal(2, added.Count);
        Assert.Equal("New", added[0].Name);
        Assert.Equal("Old", added[1].Name);
    }

    [Fact]
    public async Task ActivateAsync_SwitchesTheActiveEvent()
    {
        using var factory = new TestDbContextFactory();
        await using var repo = new EventRepository(factory);

        Assert.True(await repo.ActivateAsync(1, CancellationToken.None));
        Assert.True(await repo.ActivateAsync(2, CancellationToken.None));

        Assert.Equal([2], await GetActiveIdsAsync(factory));
    }

    [Fact]
    public async Task ActivateAsync_AlreadyActiveEvent_StaysActive()
    {
        using var factory = new TestDbContextFactory();
        await using var repo = new EventRepository(factory);

        Assert.True(await repo.ActivateAsync(1, CancellationToken.None));
        Assert.True(await repo.ActivateAsync(1, CancellationToken.None));

        Assert.Equal([1], await GetActiveIdsAsync(factory));
    }

    [Fact]
    public async Task ActivateAsync_MissingEvent_KeepsTheCurrentOneActive()
    {
        using var factory = new TestDbContextFactory();
        await using var repo = new EventRepository(factory);
        await repo.ActivateAsync(1, CancellationToken.None);

        Assert.False(await repo.ActivateAsync(999, CancellationToken.None));

        Assert.Equal([1], await GetActiveIdsAsync(factory));
    }

    [Fact]
    public async Task SaveChangesAsync_SecondActiveEvent_IsRejectedByTheDatabase()
    {
        using var factory = new TestDbContextFactory();
        await using var repo = new EventRepository(factory);
        await repo.ActivateAsync(1, CancellationToken.None);

        await repo.AddAsync(new Event { Name = "Second", IsActive = true, Date = DateTime.UtcNow, Currency = "EUR", CurrencySymbol = "€" }, CancellationToken.None);

        await Assert.ThrowsAsync<DbUpdateException>(() => repo.SaveChangesAsync(CancellationToken.None));
    }

    private static async Task<List<int>> GetActiveIdsAsync(TestDbContextFactory factory)
    {
        await using var db = factory.CreateDbContext();
        return await db.Events.Where(e => e.IsActive).Select(e => e.Id).ToListAsync();
    }
}
