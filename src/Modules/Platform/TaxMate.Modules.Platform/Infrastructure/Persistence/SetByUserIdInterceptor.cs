using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

/// <summary>
/// Проставляет Id / CreatedAt / UpdatedAt / DeletedAt и *ById при сохранении, превращает Delete в soft-delete.
/// </summary>
public class SetByUserIdInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUserAccessor _currentUser;

    public SetByUserIdInterceptor(ICurrentUserAccessor currentUser)
    {
        _currentUser = currentUser;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        SetUserProps(eventData);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        SetUserProps(eventData);
        return base.SavingChanges(eventData, result);
    }

    private void SetUserProps(DbContextEventData eventData)
    {
        if (eventData.Context is null)
            return;

        var userId = _currentUser.GetCurrentUserId();

        foreach (var entry in eventData.Context.ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State != EntityState.Added)
                continue;

            if (entry.Entity.Id == Guid.Empty)
                entry.Entity.Id = Guid.CreateVersion7();
            if (entry.Entity.CreatedAt == default)
                entry.Entity.CreatedAt = DateTimeOffset.UtcNow;
        }

        foreach (var entry in eventData.Context.ChangeTracker.Entries<IBaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedById = userId;
                if (entry.Entity.CreatedAt == default)
                    entry.Entity.CreatedAt = DateTimeOffset.UtcNow;
            }

            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedById = userId;
                entry.Entity.UpdatedAt = DateTimeOffset.UtcNow;
            }

            if (entry.State == EntityState.Deleted && entry.Entity.DeletedById == null)
            {
                entry.State = EntityState.Modified;
                entry.Entity.DeletedById = userId;
                entry.Entity.DeletedAt = DateTimeOffset.UtcNow;
            }
        }
    }
}
