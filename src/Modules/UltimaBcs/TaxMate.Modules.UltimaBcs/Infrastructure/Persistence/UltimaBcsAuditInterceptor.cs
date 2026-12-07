using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Entities;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence;

/// <summary>
/// Проставляет Id, аудит-поля и превращает физическое удаление в мягкое.
/// Пользователь берётся из <see cref="ICurrentUserAccessor"/> (если он зарегистрирован).
/// </summary>
public sealed class UltimaBcsAuditInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUserAccessor? _currentUser;

    public UltimaBcsAuditInterceptor(ICurrentUserAccessor? currentUser = null)
    {
        _currentUser = currentUser;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    private void Apply(DbContext? context)
    {
        if (context is null) return;

        var userId = _currentUser?.GetCurrentUserId();
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in context.ChangeTracker.Entries<ModuleBaseEntity>().ToList())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    if (entry.Entity.Id == Guid.Empty)
                        entry.Entity.Id = Guid.CreateVersion7();
                    if (entry.Entity.CreatedAt == default)
                        entry.Entity.CreatedAt = now;
                    entry.Entity.CreatedById ??= userId;
                    break;

                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedById = userId;
                    break;

                case EntityState.Deleted when entry.Entity.DeletedById is null:
                    entry.State = EntityState.Modified;
                    entry.Entity.DeletedAt = now;
                    entry.Entity.DeletedById = userId;
                    break;
            }
        }
    }
}
