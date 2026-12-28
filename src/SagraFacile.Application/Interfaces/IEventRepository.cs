using SagraFacile.Domain.Features.Events;

namespace SagraFacile.Application.Interfaces;

public interface IEventRepository
{
    Task<Event?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<List<Event>> GetAllOrderedByDateDescAsync(CancellationToken cancellationToken);
    Task<Event?> GetActiveAsync(CancellationToken cancellationToken);
    Task AddAsync(Event ev, CancellationToken cancellationToken);
    /// <summary>
    /// Atomically makes the given event the only active one.
    /// Returns false, leaving the active event unchanged, if the event does not exist.
    /// </summary>
    Task<bool> ActivateAsync(int id, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
