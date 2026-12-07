namespace TaxMate.Core.Abstractions;

public static class ClientIdentifierTypes
{
    public const string AgreementNumber = "agreement_number";
    public const string Inn = "inn";
    public const string AccountId = "account_id";
    public const string ExternalId = "external_id";
}

public sealed class ClientIdentifierDto
{
    public Guid? Id { get; set; }
    public string Type { get; set; } = "";
    public string Value { get; set; } = "";
}

public class ClientRecord
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = "";
    public string? Description { get; set; }
    public List<ClientIdentifierDto> Identifiers { get; set; } = [];
    public int ReportsCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class ClientDetailRecord : ClientRecord
{
    public List<ReportCatalogEntry> Reports { get; set; } = [];
}

public sealed class ClientCreateRequest
{
    public string FullName { get; set; } = "";
    public string? Description { get; set; }
    public List<ClientIdentifierDto> Identifiers { get; set; } = [];
    /// <summary>Опционально: сразу привязать отчёт модуля после создания.</summary>
    public Guid? ReportId { get; set; }
    public string? ReportTypeId { get; set; }
}

public class ClientUpdateRequest
{
    public string FullName { get; set; } = "";
    public string? Description { get; set; }
    public List<ClientIdentifierDto> Identifiers { get; set; } = [];
}

public class LinkReportClientRequest
{
    public Guid ClientId { get; set; }
    public string? ReportTypeId { get; set; }
    public ClientIdentifierDto? Identifier { get; set; }
}

/// <summary>
/// Смена клиента у отчёта: identifier переносится с прежнего клиента на нового (если занят).
/// </summary>
public class ChangeReportClientRequest
{
    public Guid ClientId { get; set; }
    public string? ReportTypeId { get; set; }
    public ClientIdentifierDto? Identifier { get; set; }
}

public interface IClientStore
{
    Task<IReadOnlyList<ClientRecord>> ListAsync(CancellationToken ct = default);
    Task<ClientDetailRecord?> GetAsync(Guid id, CancellationToken ct = default);
    Task<ClientRecord> CreateAsync(ClientCreateRequest request, CancellationToken ct = default);
    Task<ClientRecord> UpdateAsync(Guid id, ClientUpdateRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task<ClientRecord?> FindByIdentifierAsync(string type, string value, CancellationToken ct = default);
    Task EnsureIdentifierAsync(Guid clientId, string type, string value, CancellationToken ct = default);
    Task LinkReportAsync(Guid moduleReportId, LinkReportClientRequest request, CancellationToken ct = default);
    Task ChangeReportClientAsync(Guid moduleReportId, ChangeReportClientRequest request, CancellationToken ct = default);
}
