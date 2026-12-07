using Microsoft.EntityFrameworkCore;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

public sealed class ClientStore : IClientStore
{
    private readonly PlatformDbContext _db;
    private readonly IReportCatalogReader _catalogReader;
    private readonly IReportCatalogWriter _catalogWriter;
    private readonly IEnumerable<IReportClientLinker> _linkers;

    public ClientStore(
        PlatformDbContext db,
        IReportCatalogReader catalogReader,
        IReportCatalogWriter catalogWriter,
        IEnumerable<IReportClientLinker> linkers)
    {
        _db = db;
        _catalogReader = catalogReader;
        _catalogWriter = catalogWriter;
        _linkers = linkers;
    }

    public async Task<IReadOnlyList<ClientRecord>> ListAsync(CancellationToken ct = default)
    {
        var clients = await _db.Clients.AsNoTracking()
            .Include(c => c.Identifiers)
            .OrderBy(c => c.FullName)
            .ToListAsync(ct);

        var counts = await _db.ReportCatalogEntries.AsNoTracking()
            .Where(x => x.ClientId != null)
            .GroupBy(x => x.ClientId!.Value)
            .Select(g => new { ClientId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ClientId, x => x.Count, ct);

        return clients.Select(c => Map(c, counts.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<ClientDetailRecord?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _db.Clients.AsNoTracking()
            .Include(c => c.Identifiers)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null) return null;

        var reports = await _catalogReader.ListByClientAsync(id, ct);
        var record = Map(entity, reports.Count);
        return new ClientDetailRecord
        {
            Id = record.Id,
            FullName = record.FullName,
            Description = record.Description,
            Identifiers = record.Identifiers,
            ReportsCount = record.ReportsCount,
            CreatedAt = record.CreatedAt,
            UpdatedAt = record.UpdatedAt,
            Reports = reports.ToList()
        };
    }

    public async Task<ClientRecord> CreateAsync(ClientCreateRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName))
            throw new InvalidOperationException("ФИО обязательно");

        var identifiers = NormalizeIdentifiers(request.Identifiers);
        await EnsureIdentifiersAvailableAsync(identifiers, excludeClientId: null, ct);

        var entity = new ClientEntity
        {
            Id = Guid.CreateVersion7(),
            FullName = request.FullName.Trim(),
            Description = NormalizeText(request.Description)
        };

        foreach (var idf in identifiers)
        {
            entity.Identifiers.Add(new ClientIdentifierEntity
            {
                Id = Guid.CreateVersion7(),
                Type = idf.Type,
                Value = idf.Value
            });
        }

        _db.Clients.Add(entity);
        await _db.SaveChangesAsync(ct);

        if (request.ReportId is Guid reportId)
        {
            await LinkReportAsync(reportId, new LinkReportClientRequest
            {
                ClientId = entity.Id,
                ReportTypeId = request.ReportTypeId
            }, ct);
        }

        return await ReloadAsync(entity.Id, ct);
    }

    public async Task<ClientRecord> UpdateAsync(Guid id, ClientUpdateRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName))
            throw new InvalidOperationException("ФИО обязательно");

        var entity = await _db.Clients
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new InvalidOperationException("Клиент не найден");

        // Identifiers меняются только через привязку/смену клиента у отчёта, не через CRUD формы.
        entity.FullName = request.FullName.Trim();
        entity.Description = NormalizeText(request.Description);

        await _db.SaveChangesAsync(ct);

        return await ReloadAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _db.Clients
            .Include(c => c.Identifiers)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null) return;

        if (entity.Identifiers.Count > 0)
            _db.ClientIdentifiers.RemoveRange(entity.Identifiers);

        await _catalogWriter.ClearClientAsync(id, ct);

        foreach (var linker in _linkers)
            await linker.ClearClientAsync(id, ct);

        _db.Clients.Remove(entity);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<ClientRecord?> FindByIdentifierAsync(string type, string value, CancellationToken ct = default)
    {
        var typeNorm = NormalizeRequired(type);
        var valueNorm = NormalizeRequired(value);
        if (typeNorm is null || valueNorm is null) return null;

        var entity = await _db.Clients.AsNoTracking()
            .Include(c => c.Identifiers)
            .Where(c => c.Identifiers.Any(i => i.Type == typeNorm && i.Value == valueNorm))
            .FirstOrDefaultAsync(ct);

        if (entity is null) return null;
        var count = await _catalogReader.CountByClientAsync(entity.Id, ct);
        return Map(entity, count);
    }

    public async Task EnsureIdentifierAsync(Guid clientId, string type, string value, CancellationToken ct = default)
    {
        var typeNorm = NormalizeRequired(type) ?? throw new InvalidOperationException("Тип идентификатора обязателен");
        var valueNorm = NormalizeRequired(value) ?? throw new InvalidOperationException("Значение идентификатора обязательно");

        var existing = await _db.ClientIdentifiers
            .FirstOrDefaultAsync(i => i.Type == typeNorm && i.Value == valueNorm, ct);

        if (existing is not null)
        {
            if (existing.ClientId != clientId)
                throw new InvalidOperationException(
                    $"Идентификатор {typeNorm}: {valueNorm} уже принадлежит другому клиенту");
            return;
        }

        var clientExists = await _db.Clients.AnyAsync(c => c.Id == clientId, ct);
        if (!clientExists)
            throw new InvalidOperationException("Клиент не найден");

        _db.ClientIdentifiers.Add(new ClientIdentifierEntity
        {
            Id = Guid.CreateVersion7(),
            ClientId = clientId,
            Type = typeNorm,
            Value = valueNorm
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task LinkReportAsync(Guid moduleReportId, LinkReportClientRequest request, CancellationToken ct = default)
    {
        await BindReportToClientAsync(
            moduleReportId,
            request.ClientId,
            request.ReportTypeId,
            request.Identifier,
            moveIdentifierIfOwned: false,
            ct);
    }

    public async Task ChangeReportClientAsync(
        Guid moduleReportId,
        ChangeReportClientRequest request,
        CancellationToken ct = default)
    {
        await BindReportToClientAsync(
            moduleReportId,
            request.ClientId,
            request.ReportTypeId,
            request.Identifier,
            moveIdentifierIfOwned: true,
            ct);
    }

    private async Task BindReportToClientAsync(
        Guid moduleReportId,
        Guid clientId,
        string? reportTypeId,
        ClientIdentifierDto? identifier,
        bool moveIdentifierIfOwned,
        CancellationToken ct)
    {
        var client = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId, ct)
                     ?? throw new InvalidOperationException("Клиент не найден");

        if (identifier is not null)
        {
            if (moveIdentifierIfOwned)
                await MoveOrAssignIdentifierAsync(client.Id, identifier.Type, identifier.Value, ct);
            else
                await EnsureIdentifierAsync(client.Id, identifier.Type, identifier.Value, ct);
        }

        var typeId = reportTypeId?.Trim();
        ReportCatalogEntry? catalogEntry = null;
        if (!string.IsNullOrWhiteSpace(typeId))
            catalogEntry = await _catalogReader.GetByModuleReportAsync(typeId, moduleReportId, ct);
        catalogEntry ??= await _catalogReader.GetByModuleReportIdAsync(moduleReportId, ct);

        typeId = catalogEntry?.ReportTypeId ?? typeId;
        if (string.IsNullOrWhiteSpace(typeId))
            throw new InvalidOperationException("Не удалось определить тип отчёта для привязки");

        await _catalogWriter.SetClientAsync(typeId, moduleReportId, client.Id, ct);

        var linker = _linkers.FirstOrDefault(l =>
            string.Equals(l.ReportTypeId, typeId, StringComparison.OrdinalIgnoreCase));
        if (linker is not null)
            await linker.SetClientAsync(moduleReportId, client.Id, ct);
    }

    /// <summary>
    /// Назначает identifier клиенту. Если пара (type, value) уже у другого — переносит владение.
    /// </summary>
    private async Task MoveOrAssignIdentifierAsync(
        Guid clientId,
        string type,
        string value,
        CancellationToken ct)
    {
        var typeNorm = NormalizeRequired(type) ?? throw new InvalidOperationException("Тип идентификатора обязателен");
        var valueNorm = NormalizeRequired(value) ?? throw new InvalidOperationException("Значение идентификатора обязательно");

        var existing = await _db.ClientIdentifiers
            .FirstOrDefaultAsync(i => i.Type == typeNorm && i.Value == valueNorm, ct);

        if (existing is not null)
        {
            if (existing.ClientId != clientId)
                existing.ClientId = clientId;
            await _db.SaveChangesAsync(ct);
            return;
        }

        var clientExists = await _db.Clients.AnyAsync(c => c.Id == clientId, ct);
        if (!clientExists)
            throw new InvalidOperationException("Клиент не найден");

        _db.ClientIdentifiers.Add(new ClientIdentifierEntity
        {
            Id = Guid.CreateVersion7(),
            ClientId = clientId,
            Type = typeNorm,
            Value = valueNorm
        });
        await _db.SaveChangesAsync(ct);
    }

    private async Task<ClientRecord> ReloadAsync(Guid id, CancellationToken ct)
    {
        var entity = await _db.Clients.AsNoTracking()
            .Include(c => c.Identifiers)
            .FirstAsync(c => c.Id == id, ct);
        var count = await _catalogReader.CountByClientAsync(id, ct);
        return Map(entity, count);
    }

    private async Task EnsureIdentifiersAvailableAsync(
        IReadOnlyList<ClientIdentifierDto> identifiers,
        Guid? excludeClientId,
        CancellationToken ct)
    {
        if (identifiers.Count == 0) return;

        var types = identifiers.Select(i => i.Type).ToList();
        var values = identifiers.Select(i => i.Value).ToList();

        var occupied = await _db.ClientIdentifiers.AsNoTracking()
            .Where(i => types.Contains(i.Type) && values.Contains(i.Value))
            .ToListAsync(ct);

        foreach (var idf in identifiers)
        {
            var clash = occupied.FirstOrDefault(o =>
                o.Type == idf.Type &&
                o.Value == idf.Value &&
                (!excludeClientId.HasValue || o.ClientId != excludeClientId.Value));
            if (clash is not null)
                throw new InvalidOperationException(
                    $"Идентификатор {idf.Type}: {idf.Value} уже принадлежит другому клиенту");
        }
    }

    private static List<ClientIdentifierDto> NormalizeIdentifiers(IEnumerable<ClientIdentifierDto>? source)
    {
        var list = new List<ClientIdentifierDto>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in source ?? [])
        {
            var type = NormalizeRequired(raw.Type);
            var value = NormalizeRequired(raw.Value);
            if (type is null || value is null) continue;

            var key = $"{type}\u0000{value}";
            if (!seen.Add(key))
                throw new InvalidOperationException($"Дубликат идентификатора в запросе: {type}: {value}");

            list.Add(new ClientIdentifierDto
            {
                Id = raw.Id,
                Type = type,
                Value = value
            });
        }

        return list;
    }

    private static string? NormalizeRequired(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeText(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ClientRecord Map(ClientEntity e, int reportsCount) => new()
    {
        Id = e.Id,
        FullName = e.FullName,
        Description = e.Description,
        Identifiers = e.Identifiers
            .OrderBy(i => i.Type)
            .ThenBy(i => i.Value)
            .Select(i => new ClientIdentifierDto
            {
                Id = i.Id,
                Type = i.Type,
                Value = i.Value
            })
            .ToList(),
        ReportsCount = reportsCount,
        CreatedAt = e.CreatedAt,
        UpdatedAt = e.UpdatedAt
    };
}
