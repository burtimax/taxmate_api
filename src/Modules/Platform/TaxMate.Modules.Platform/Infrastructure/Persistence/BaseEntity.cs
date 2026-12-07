using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

/// <summary>
/// Базовая сущность БД. Аудит-поля хранятся как обычные Guid-колонки (без FK и навигаций на UserEntity).
/// </summary>
public class BaseEntity : IBaseEntity
{
    /// <summary>
    /// ИД сущности.
    /// </summary>
    [Comment("ИД сущности.")]
    [JsonPropertyOrder(int.MinValue)]
    public Guid Id { get; set; }

    /// <summary>
    /// Когда сущность была создана.
    /// </summary>
    [Comment("Когда сущность была создана.")]
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Кто создал сущность.
    /// </summary>
    [Comment("Кто создал сущность.")]
    [JsonIgnore]
    public Guid? CreatedById { get; set; }

    /// <summary>
    /// Когда сущность была в последний раз обновлена.
    /// </summary>
    [Comment("Когда сущность была в последний раз обновлена.")]
    [JsonIgnore]
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>
    /// Кто обновил сущность.
    /// </summary>
    [Comment("Кто обновил сущность.")]
    [JsonIgnore]
    public Guid? UpdatedById { get; set; }

    /// <summary>
    /// Когда сущность была удалена.
    /// </summary>
    [Comment("Когда сущность была удалена.")]
    [JsonIgnore]
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Кто удалил сущность.
    /// </summary>
    [Comment("Кто удалил сущность.")]
    [JsonIgnore]
    public Guid? DeletedById { get; set; }
}
