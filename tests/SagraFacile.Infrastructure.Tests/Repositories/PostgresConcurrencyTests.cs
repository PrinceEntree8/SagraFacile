using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NSubstitute;
using SagraFacile.Application.Exceptions;
using SagraFacile.Application.Interfaces;
using SagraFacile.Domain.Features.Events;
using SagraFacile.Domain.Features.Reservations;
using SagraFacile.Infrastructure.Repositories;

namespace SagraFacile.Infrastructure.Tests.Repositories;

/// <summary>Races that SQLite cannot reproduce because its in-memory tests share one connection.</summary>
public class PostgresConcurrencyTests
{
    [PostgresFact]
    public async Task ActivateAsync_ConcurrentActivations_LeaveExactlyOneActiveEvent()
    {
        await using var database = new PostgresTestDatabase();
        await using var db = database.CreateDbContext();
        await db.Database.MigrateAsync();
        var events = Enumerable.Range(1, 4).Select(i => new Event { Name = $"E{i}", Currency = "EUR", CurrencySymbol = "€" }).ToList();
        db.Events.AddRange(events);
        await db.SaveChangesAsync();

        for (var round = 0; round < 50; round++)
        {
            await Task.WhenAll(events.Select(async e =>
            {
                await using var repo = new EventRepository(database);
                Assert.True(await repo.ActivateAsync(e.Id, CancellationToken.None));
            }));

            Assert.Equal(1, await db.Events.CountAsync(e => e.IsActive));
        }
    }

    [PostgresFact]
    public async Task SaveChangesAsync_ConcurrentUpdates_OnlyOneSucceeds()
    {
        await using var database = new PostgresTestDatabase();
        await using var db = database.CreateDbContext();
        await db.Database.MigrateAsync();
        var ev = new Event { Name = "E", Currency = "EUR", CurrencySymbol = "€" };
        db.Events.Add(ev);
        await db.SaveChangesAsync();

        for (var round = 1; round <= 20; round++)
        {
            var reservation = new Reservation { EventId = ev.Id, SequenceNumber = round, CustomerName = "Mario", PartySize = 2, Status = ReservationStatus.Called };
            db.Reservations.Add(reservation);
            await db.SaveChangesAsync();

            await using var first = new ReservationRepository(database, Substitute.For<IReservationNotifier>());
            await using var second = new ReservationRepository(database, Substitute.For<IReservationNotifier>());
            (await first.GetByIdAsync(reservation.Id, CancellationToken.None))!.Status = ReservationStatus.Seated;
            (await second.GetByIdAsync(reservation.Id, CancellationToken.None))!.Status = ReservationStatus.Voided;

            var saved = await Task.WhenAll(TrySave(first), TrySave(second));

            Assert.Single(saved, s => s);
        }

        static async Task<bool> TrySave(ReservationRepository repo)
        {
            try
            {
                await repo.SaveChangesAsync(CancellationToken.None);
                return true;
            }
            catch (RepositoryConcurrencyException)
            {
                return false;
            }
        }
    }

    [PostgresFact]
    public async Task SingleActiveEventMigration_KeepsOnlyTheMostRecentActiveEvent()
    {
        await using var database = new PostgresTestDatabase();
        await using var db = database.CreateDbContext();
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(m => m.EndsWith("_SingleActiveEvent"));
        await migrator.MigrateAsync(migrations[index - 1]);

        var date = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc);
        db.Events.AddRange(
            new Event { Name = "Old", Date = date, IsActive = true, Currency = "EUR", CurrencySymbol = "€" },
            new Event { Name = "Recent", Date = date.AddDays(7), IsActive = true, Currency = "EUR", CurrencySymbol = "€" },
            new Event { Name = "Inactive", Date = date.AddDays(14), IsActive = false, Currency = "EUR", CurrencySymbol = "€" });
        await db.SaveChangesAsync();

        await migrator.MigrateAsync(migrations[index]);

        var active = await db.Events.AsNoTracking().Where(e => e.IsActive).ToListAsync();
        Assert.Equal("Recent", Assert.Single(active).Name);
    }
}
