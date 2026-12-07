namespace TaxMate.Core.Abstractions;

public interface ICurrentUserAccessor
{
    Guid? GetCurrentUserId();
}
