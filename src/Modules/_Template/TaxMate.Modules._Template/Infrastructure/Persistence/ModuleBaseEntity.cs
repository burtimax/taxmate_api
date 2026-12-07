namespace TaxMate.Modules._Template.Infrastructure.Persistence;

/// <summary>
/// Базовая сущность модуля: идентификатор, аудит (только Guid-ссылки на пользователей) и мягкое удаление.
/// Навигаций на пользователей и клиентов нет — модуль изолирован от Platform.
/// </summary>
public abstract class ModuleBaseEntity
{
    public Guid Id { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedById { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }

    /// <summary>Мягкое удаление: запись с DeletedAt != null считается удалённой.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedById { get; set; }
}
