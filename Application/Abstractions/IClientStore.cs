namespace Application.Abstractions;

public sealed class ClientRecord
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = "";
    public string? Inn { get; set; }
    public string? AgreementNumber { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class ClientUpsertRequest
{
    public Guid? Id { get; set; }
    public string FullName { get; set; } = "";
    public string? Inn { get; set; }
    public string? AgreementNumber { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
}

public interface IClientStore
{
    Task<IReadOnlyList<ClientRecord>> ListAsync(string? query, CancellationToken ct = default);
    Task<ClientRecord?> GetAsync(Guid id, CancellationToken ct = default);
    Task<ClientRecord> UpsertAsync(ClientUpsertRequest request, CancellationToken ct = default);
    Task<ClientRecord> FindOrCreateAsync(
        string? fullName,
        string? agreementNumber,
        string? inn = null,
        string? phone = null,
        CancellationToken ct = default);
    Task SoftDeleteAsync(Guid id, CancellationToken ct = default);
}
