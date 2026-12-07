using Microsoft.EntityFrameworkCore;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Entities;

/// <summary>
/// Базовая сущность модуля: идентификатор, аудит (только Guid-ссылки на пользователей) и мягкое удаление.
/// Навигаций на пользователей и клиентов нет — модуль изолирован от Platform.
/// </summary>
public abstract class ModuleBaseEntity
{
    [Comment("ИД сущности.")]
    public Guid Id { get; set; }

    [Comment("Когда сущность была создана.")]
    public DateTimeOffset CreatedAt { get; set; }

    [Comment("Кто создал сущность.")]
    public Guid? CreatedById { get; set; }

    [Comment("Когда сущность была в последний раз обновлена.")]
    public DateTimeOffset? UpdatedAt { get; set; }

    [Comment("Кто обновил сущность.")]
    public Guid? UpdatedById { get; set; }

    [Comment("Когда сущность была удалена.")]
    public DateTimeOffset? DeletedAt { get; set; }

    [Comment("Кто удалил сущность.")]
    public Guid? DeletedById { get; set; }
}
