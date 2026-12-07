using Microsoft.EntityFrameworkCore;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

/// <summary>
/// Клиент (налогоплательщик) — реестр общий для программы.
/// Внешние ключи связи с отчётами — в <see cref="ClientIdentifierEntity"/>.
/// </summary>
public class ClientEntity : BaseEntity
{
    [Comment("ФИО клиента.")]
    public string FullName { get; set; } = "";

    [Comment("Описание / заметки о клиенте.")]
    public string? Description { get; set; }

    public ICollection<ClientIdentifierEntity> Identifiers { get; set; } = new List<ClientIdentifierEntity>();
}
