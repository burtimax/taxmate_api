using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Db.App.Entities;

/// <summary>
/// Клиент (налогоплательщик) — реестр общий для программы.
/// </summary>
public class ClientEntity : BaseEntity
{
    [Comment("ФИО клиента.")]
    public string FullName { get; set; } = "";

    [Comment("ИНН.")]
    public string? Inn { get; set; }

    [Comment("Номер договора / соглашения.")]
    public string? AgreementNumber { get; set; }

    [Comment("Телефон.")]
    public string? Phone { get; set; }

    [Comment("Email.")]
    public string? Email { get; set; }

    [Comment("Заметки.")]
    public string? Notes { get; set; }

    [JsonIgnore]
    public List<TaxReportEntity> Reports { get; set; } = [];

    [JsonIgnore]
    public List<OpenPositionLotEntity> OpenLots { get; set; } = [];
}
