using Microsoft.EntityFrameworkCore;
using SagraFacile.Application.Interfaces;
using SagraFacile.Domain.Features.Events;
using SagraFacile.Infrastructure.Data;

namespace SagraFacile.Infrastructure.Repositories;

public class EventRepository : IEventRepository, IAsyncDisposable
{
    private readonly ApplicationDbContext _db;

    public EventRepository(IDbContextFactory<ApplicationDbContext> factory)
        => _db = factory.CreateDbContext();

    public Task<Event?> GetActiveAsync(CancellationToken cancellationToken)
        => _db.Events.FirstOrDefaultAsync(e => e.IsActive, cancellationToken);

    public Task<Event?> GetByIdAsync(int id, CancellationToken cancellationToken)
        => _db.Events.FindAsync([id], cancellationToken).AsTask();

    public Task<List<Event>> GetAllOrderedByDateDescAsync(CancellationToken cancellationToken)
        => _db.Events.OrderByDescending(e => e.Date).ToListAsync(cancellationToken);

    public async Task AddAsync(Event ev, CancellationToken cancellationToken)
        => await _db.Events.AddAsync(ev, cancellationToken);

    public async Task<bool> ActivateAsync(int id, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        // Serializes activations across app instances; released when the transaction ends.
        if (_db.Database.IsNpgsql())
        {
            await _db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtext('event_activation'))",
                cancellationToken);
        }

        // Deactivate first: the unique index on IsActive allows only one active event at a time.
        await _db.Events
            .Where(e => e.IsActive && e.Id != id)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsActive, false), cancellationToken);

        var activated = await _db.Events
            .Where(e => e.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsActive, true), cancellationToken);

        // The event no longer exists: roll back so the current one stays active.
        if (activated == 0)
            return false;

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);

    public ValueTask DisposeAsync() => _db.DisposeAsync();
}
