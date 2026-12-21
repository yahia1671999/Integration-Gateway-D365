using System.Text.Json;

namespace MockNafeza.Api;

/// <summary>
/// Own independent data store for the mock third party. Not linked to Gateway DB.
/// JSON persistence is for local integration testing only, not production concurrency.
/// </summary>
public sealed class MockShipmentStore(IConfiguration config)
{
    private readonly SemaphoreSlim _mutex = new(1, 1);
    private readonly string _path = !string.IsNullOrWhiteSpace(config["Mock:DataFile"])
        ? Path.GetFullPath(config["Mock:DataFile"]!)
        : Path.Combine(AppContext.BaseDirectory, "MockData", "shipments.json");
    private readonly string _seedPath = Path.Combine(AppContext.BaseDirectory, "Seed", "shipments.json");
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true, WriteIndented = true
    };
    private List<MockShipment> _shipments = [];

    public async Task InitializeAsync(CancellationToken ct)
    {
        await _mutex.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            if (!File.Exists(_path))
            {
                var first = await ReadSeedAsync(ct);
                _shipments = first;
                await PersistLockedAsync(ct);
            }
            else
            {
                var json = await File.ReadAllTextAsync(_path, ct);
                var stored = JsonSerializer.Deserialize<List<MockShipment>>(json, _json)
                    ?? throw new InvalidOperationException("Mock database is empty/corrupted");
                if (stored.Any(x => MockValidation.Validate(x).Count > 0))
                    throw new InvalidOperationException("Mock database contains invalid shipments");
                _shipments = stored;
                // Upgrade known fictional identities and add only the six additional fixture IDs.
                // Preserve existing rows, their status, and all separate workflow records.
                var seeds = await ReadSeedAsync(ct);
                var changed = false;
                foreach (var shipment in _shipments)
                {
                    var seed = seeds.FirstOrDefault(x => x.Acid == shipment.Acid &&
                        x.CommercialRegister == shipment.CommercialRegister && x.ImporterName == shipment.ImporterName);
                    if (seed is not null && shipment.TaxRegistrationNumber.Length == 0)
                    {
                        shipment.TaxRegistrationNumber = seed.TaxRegistrationNumber;
                        changed = true;
                    }
                }
                foreach (var seed in seeds.Where(x => x.Acid is "9900000002026120504" or "9900000002026120505" or "9900000002026120506" or "9900000002026120507" or "9900000002026120508" or "9900000002026120509"))
                {
                    if (_shipments.Any(x => x.Acid == seed.Acid)) continue;
                    _shipments.Add(seed);
                    changed = true;
                }
                if (changed) await PersistLockedAsync(ct);
            }
        }
        finally { _mutex.Release(); }
    }

    public async Task<IReadOnlyList<MockShipment>> ListAsync(CancellationToken ct)
    {
        await _mutex.WaitAsync(ct);
        try { return Clone(_shipments).OrderBy(x => x.Acid).ToList(); }
        finally { _mutex.Release(); }
    }

    public async Task<MockShipment?> FindAsync(string aci, CancellationToken ct)
    {
        await _mutex.WaitAsync(ct);
        try
        {
            var s = _shipments.FirstOrDefault(x => x.Acid == aci);
            return s is null ? null : Clone(s);
        }
        finally { _mutex.Release(); }
    }

    public async Task<bool> ChangeStatusAsync(string aci, string status, string? reason, CancellationToken ct)
    {
        await _mutex.WaitAsync(ct);
        try
        {
            var index = _shipments.FindIndex(x => x.Acid == aci);
            if (index < 0) return false;
            var copy = Clone(_shipments[index]);
            copy.Status = status;
            copy.Reason = reason;
            if (MockValidation.Validate(copy).Count > 0)
                throw new InvalidOperationException("DECLARATION_ITEMS_REQUIRED");
            var next = new List<MockShipment>(_shipments);
            next[index] = copy;
            await PersistLockedAsync(ct, next);
            _shipments = next;
            return true;
        }
        finally { _mutex.Release(); }
    }

    public async Task<bool> ChangeDeclarationPartsAsync(DeclarationPartsChange p, CancellationToken ct)
    {
        await _mutex.WaitAsync(ct);
        try
        {
            var index = _shipments.FindIndex(x => x.Acid == p.Acid);
            if (index < 0) return false;
            var copy = Clone(_shipments[index]);
            copy.DeclarationYear = p.DeclarationYear;
            copy.DeclarationPart2 = p.DeclarationPart2;
            copy.DeclarationPart3 = p.DeclarationPart3;
            copy.DeclarationPart4 = p.DeclarationPart4;
            copy.DeclarationPart5 = p.DeclarationPart5;
            copy.DeclarationPart6 = p.DeclarationPart6;
            if (MockValidation.Validate(copy).Count > 0)
                throw new WorkflowError(422,"INVALID_DECLARATION_PARTS");
            var next = new List<MockShipment>(_shipments);
            next[index] = copy;
            await PersistLockedAsync(ct, next);
            _shipments = next;
            return true;
        }
        finally { _mutex.Release(); }
    }

    public async Task<bool> ChangeTaxRegistrationAsync(string aci, string tax, CancellationToken ct)
    {
        await _mutex.WaitAsync(ct);
        try
        {
            var s = _shipments.FirstOrDefault(x => x.Acid == aci);
            if (s is null) return false;
            s.TaxRegistrationNumber = tax;
            await PersistLockedAsync(ct);
            return true;
        }
        finally { _mutex.Release(); }
    }

    public async Task<int> ImportAsync(IReadOnlyList<MockShipment> batch, CancellationToken ct)
    {
        await _mutex.WaitAsync(ct);
        try
        {
            var fresh = Clone(_shipments);
            var index = fresh.ToDictionary(x => x.Acid, StringComparer.Ordinal);
            foreach (var item in batch) index[item.Acid] = Clone(item);
            _shipments = index.Values.OrderBy(x => x.Acid).ToList();
            await PersistLockedAsync(ct);
            return batch.Count;
        }
        finally { _mutex.Release(); }
    }

    public async Task ResetAsync(CancellationToken ct)
    {
        await _mutex.WaitAsync(ct);
        try
        {
            _shipments = await ReadSeedAsync(ct);
            await PersistLockedAsync(ct);
        }
        finally { _mutex.Release(); }
    }

    private async Task<List<MockShipment>> ReadSeedAsync(CancellationToken ct)
    {
        var raw = await File.ReadAllTextAsync(_seedPath, ct);
        var list = JsonSerializer.Deserialize<List<MockShipment>>(raw, _json)
            ?? throw new InvalidOperationException("Missing mock data seed");
        if (list.Any(x => MockValidation.Validate(x).Count > 0))
            throw new InvalidOperationException("Invalid mock seed");
        return list;
    }
    private T Clone<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, _json), _json)!;

    private async Task PersistLockedAsync(CancellationToken ct, List<MockShipment>? next = null)
    {
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(next ?? _shipments, _json), ct);
            File.Move(temp, _path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
