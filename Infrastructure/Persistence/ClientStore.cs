using Application.Abstractions;
using Infrastructure.Db.App;
using Infrastructure.Db.App.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public sealed class ClientStore : IClientStore
{
    private readonly AppDbContext _db;

    public ClientStore(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<ClientRecord>> ListAsync(string? query, CancellationToken ct = default)
    {
        var q = _db.Clients.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            q = q.Where(c =>
                c.FullName.Contains(term) ||
                (c.Inn != null && c.Inn.Contains(term)) ||
                (c.AgreementNumber != null && c.AgreementNumber.Contains(term)) ||
                (c.Phone != null && c.Phone.Contains(term)) ||
                (c.Email != null && c.Email.Contains(term)));
        }

        var list = await q.OrderBy(c => c.FullName).ToListAsync(ct);
        return list.Select(Map).ToList();
    }

    public async Task<ClientRecord?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        return entity is null ? null : Map(entity);
    }

    public async Task<ClientRecord> UpsertAsync(ClientUpsertRequest request, CancellationToken ct = default)
    {
        ClientEntity entity;
        if (request.Id is Guid id)
        {
            entity = await _db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct)
                     ?? throw new InvalidOperationException("Клиент не найден");
        }
        else
        {
            entity = new ClientEntity { Id = Guid.CreateVersion7() };
            _db.Clients.Add(entity);
        }

        entity.FullName = request.FullName.Trim();
        entity.Inn = Normalize(request.Inn);
        entity.AgreementNumber = Normalize(request.AgreementNumber);
        entity.Phone = Normalize(request.Phone);
        entity.Email = Normalize(request.Email);
        entity.Notes = request.Notes?.Trim();

        await _db.SaveChangesAsync(ct);
        return Map(entity);
    }

    public async Task<ClientRecord> FindOrCreateAsync(
        string? fullName,
        string? agreementNumber,
        string? inn = null,
        string? phone = null,
        CancellationToken ct = default)
    {
        var agreement = Normalize(agreementNumber);
        var innNorm = Normalize(inn);
        var phoneNorm = Normalize(phone);
        var name = string.IsNullOrWhiteSpace(fullName) ? "Без имени" : fullName.Trim();

        ClientEntity? found = null;
        if (!string.IsNullOrEmpty(agreement))
            found = await _db.Clients.FirstOrDefaultAsync(c => c.AgreementNumber == agreement, ct);
        if (found is null && !string.IsNullOrEmpty(innNorm))
            found = await _db.Clients.FirstOrDefaultAsync(c => c.Inn == innNorm, ct);
        if (found is null && !string.IsNullOrEmpty(phoneNorm))
            found = await _db.Clients.FirstOrDefaultAsync(c => c.Phone == phoneNorm, ct);
        if (found is null && !string.IsNullOrWhiteSpace(fullName))
            found = await _db.Clients.FirstOrDefaultAsync(c => c.FullName == name, ct);

        if (found is not null)
        {
            var changed = false;
            if (string.IsNullOrEmpty(found.AgreementNumber) && !string.IsNullOrEmpty(agreement))
            {
                found.AgreementNumber = agreement;
                changed = true;
            }
            if (string.IsNullOrEmpty(found.Inn) && !string.IsNullOrEmpty(innNorm))
            {
                found.Inn = innNorm;
                changed = true;
            }
            if (string.IsNullOrEmpty(found.Phone) && !string.IsNullOrEmpty(phoneNorm))
            {
                found.Phone = phoneNorm;
                changed = true;
            }
            if (changed) await _db.SaveChangesAsync(ct);
            return Map(found);
        }

        return await UpsertAsync(new ClientUpsertRequest
        {
            FullName = name,
            AgreementNumber = agreement,
            Inn = innNorm,
            Phone = phoneNorm
        }, ct);
    }

    public async Task SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null) return;
        _db.Clients.Remove(entity);
        await _db.SaveChangesAsync(ct);
    }

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ClientRecord Map(ClientEntity e) => new()
    {
        Id = e.Id,
        FullName = e.FullName,
        Inn = e.Inn,
        AgreementNumber = e.AgreementNumber,
        Phone = e.Phone,
        Email = e.Email,
        Notes = e.Notes,
        CreatedAt = e.CreatedAt,
        UpdatedAt = e.UpdatedAt
    };
}
