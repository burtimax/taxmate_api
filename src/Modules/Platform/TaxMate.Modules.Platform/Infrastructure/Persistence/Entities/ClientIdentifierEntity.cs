using Microsoft.EntityFrameworkCore;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

/// <summary>
/// Внешний идентификатор клиента (договор, ИНН и т.п.). Пара (type, value) уникальна.
/// </summary>
public class ClientIdentifierEntity : BaseEntity
{
    [Comment("Клиент.")]
    public Guid ClientId { get; set; }

    public ClientEntity? Client { get; set; }

    [Comment("Тип идентификатора: agreement_number, inn, account_id, external_id, …")]
    public string Type { get; set; } = "";

    [Comment("Значение идентификатора.")]
    public string Value { get; set; } = "";
}
