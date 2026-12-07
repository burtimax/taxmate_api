namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

/// <summary>
/// Сущность, принадлежащая тенанту.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}
