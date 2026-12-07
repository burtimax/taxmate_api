namespace TaxMate.Core.Abstractions;

/// <summary>
/// Модуль отчёта обновляет владение отчётом (ClientId) без FK на Platform.
/// Host регистрирует реализации отчётных модулей; Platform диспатчит по ReportTypeId.
/// </summary>
public interface IReportClientLinker
{
    string ReportTypeId { get; }

    /// <summary>Установить или снять клиента у конкретного отчёта модуля.</summary>
    Task SetClientAsync(Guid moduleReportId, Guid? clientId, CancellationToken ct = default);

    /// <summary>Снять клиента со всех отчётов модуля при удалении клиента.</summary>
    Task ClearClientAsync(Guid clientId, CancellationToken ct = default);
}
