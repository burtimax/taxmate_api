namespace TaxMate.Modules._Template.Infrastructure.Persistence;

/// <summary>
/// Сохранённый отчёт модуля.
/// TODO: добавьте поля под вашу предметную область (или вынесите строки/операции в отдельные сущности).
/// </summary>
public sealed class SampleReportEntity : ModuleBaseEntity
{
    /// <summary>Клиент платформы. Только Guid — БЕЗ внешнего ключа на схему Platform.</summary>
    public Guid ClientId { get; set; }

    public int? TaxYear { get; set; }

    public string? SourceFileName { get; set; }

    public string? Agreement { get; set; }

    /// <summary>Сериализованный SampleReportDocument (jsonb).</summary>
    public string? DocumentJson { get; set; }
}
