namespace Infrastructure.Db;

/// <summary>
/// Сущность, принадлежащая тенанту.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}
