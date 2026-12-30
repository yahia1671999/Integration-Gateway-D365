using System.Collections.Concurrent;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace IntegrationGateway.Api;

public interface IShipmentStore
{
    Task InitializeAsync(CancellationToken ct);
    Task<IReadOnlyList<Shipment>> ListAsync(CancellationToken ct);
    Task<Shipment?> FindAsync(string acid, CancellationToken ct);
    Task UpsertAsync(IReadOnlyList<Shipment> shipments, CancellationToken ct);
    Task<bool> SetStatusAsync(string acid, string status, CancellationToken ct);
    Task AddAuditAsync(AuditEntry entry, CancellationToken ct);
    Task<IReadOnlyList<AuditEntry>> AuditAsync(int take, CancellationToken ct);
}

public static class DemoSeed
{
    public static IReadOnlyList<Shipment> Read()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Seed", "demo-shipments.json");
        var shipments = JsonSerializer.Deserialize<List<Shipment>>(File.ReadAllText(path), GatewayJson.Options)
            ?? throw new InvalidOperationException("Demo shipments are missing");
        if (shipments.Count != 6 || shipments.Select(s => s.Acid).Distinct().Count() != shipments.Count || shipments.Any(s => ShipmentRules.Validate(s).Count != 0))
            throw new InvalidOperationException("Invalid demo shipments");
        return shipments;
    }
}

/// <summary>Development-only: process memory, not shared and not durable.</summary>
public sealed class MemoryShipmentStore(IConfiguration config) : IShipmentStore
{
    private readonly ConcurrentDictionary<string, Shipment> _shipments = new(StringComparer.Ordinal);
    private readonly List<AuditEntry> _audit = [];
    private readonly object _gate = new();

    public Task InitializeAsync(CancellationToken ct)
    {
        // In MOCK mode this store begins empty. ACI records are fetched from the independent mock API.
        if (!(config["Gateway:Mode"] ?? "SIMULATION").Equals("SIMULATION", StringComparison.OrdinalIgnoreCase))
            return Task.CompletedTask;
        foreach (var s in DemoSeed.Read()) _shipments.TryAdd(s.Acid, GatewayJson.Clone(s));
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<Shipment>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Shipment>>(_shipments.Values.OrderBy(s => s.Acid)
            .Select(GatewayJson.Clone).ToList());

    public Task<Shipment?> FindAsync(string acid, CancellationToken ct) =>
        Task.FromResult(_shipments.TryGetValue(acid, out var item) ? GatewayJson.Clone(item) : null);

    public Task UpsertAsync(IReadOnlyList<Shipment> shipments, CancellationToken ct)
    {
        lock (_gate)
            foreach (var s in shipments) _shipments[s.Acid] = GatewayJson.Clone(s);
        return Task.CompletedTask;
    }

    public Task<bool> SetStatusAsync(string acid, string status, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_shipments.TryGetValue(acid, out var s)) return Task.FromResult(false);
            var copy = GatewayJson.Clone(s);
            copy.Status = status;
            _shipments[acid] = copy;
            return Task.FromResult(true);
        }
    }
    public Task AddAuditAsync(AuditEntry entry, CancellationToken ct)
    {
        lock (_gate)
        {
            _audit.Insert(0, entry);
            if (_audit.Count > 1000) _audit.RemoveRange(1000, _audit.Count - 1000);
        }
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<AuditEntry>> AuditAsync(int take, CancellationToken ct)
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<AuditEntry>>(_audit.Take(take).ToList());
    }
}

/// <summary>PostgreSQL provider for shared, durable staging/production storage.</summary>
public sealed class PostgresShipmentStore(NpgsqlDataSource dataSource, IConfiguration configuration) : IShipmentStore
{
    public async Task InitializeAsync(CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using (var init = new NpgsqlCommand("""
            CREATE TABLE IF NOT EXISTS gateway_shipments (
              acid text PRIMARY KEY,
              payload jsonb NOT NULL,
              updated_at timestamptz NOT NULL DEFAULT now()
            );
            ALTER TABLE gateway_shipments ALTER COLUMN acid TYPE text;
            CREATE TABLE IF NOT EXISTS gateway_audit (
              id uuid PRIMARY KEY,
              occurred_at timestamptz NOT NULL,
              acid text NOT NULL,
              action text NOT NULL,
              result text NOT NULL,
              correlation_id text NOT NULL,
              details text NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_gateway_audit_occurred_at
              ON gateway_audit (occurred_at DESC);
            """, conn))
            await init.ExecuteNonQueryAsync(ct);

        // Seed test fixtures only in SIMULATION. MOCK and LIVE must not preload Gateway data.
        if (!(configuration["Gateway:Mode"] ?? "SIMULATION").Equals("SIMULATION", StringComparison.OrdinalIgnoreCase)) return;
        // Non-destructive seed in SIMULATION only. Existing IDs remain unchanged.
        foreach (var s in DemoSeed.Read())
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO gateway_shipments(acid,payload) VALUES (@acid,@json)
                ON CONFLICT(acid) DO NOTHING
                """, conn);
            cmd.Parameters.AddWithValue("acid", s.Acid);
            cmd.Parameters.Add("json", NpgsqlDbType.Jsonb).Value = JsonSerializer.Serialize(s, GatewayJson.Options);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    public async Task<IReadOnlyList<Shipment>> ListAsync(CancellationToken ct)
    {
        var list = new List<Shipment>();
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT payload::text FROM gateway_shipments ORDER BY acid", conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var item = JsonSerializer.Deserialize<Shipment>(reader.GetString(0), GatewayJson.Options);
            if (item is not null) list.Add(item);
        }
        return list;
    }

    public async Task<Shipment?> FindAsync(string acid, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT payload::text FROM gateway_shipments WHERE acid=@acid", conn);
        cmd.Parameters.AddWithValue("acid", acid);
        var raw = await cmd.ExecuteScalarAsync(ct) as string;
        return raw is null ? null : JsonSerializer.Deserialize<Shipment>(raw, GatewayJson.Options);
    }

    public async Task UpsertAsync(IReadOnlyList<Shipment> shipments, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        foreach (var s in shipments)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO gateway_shipments(acid,payload,updated_at)
                VALUES (@acid,@json,now())
                ON CONFLICT(acid) DO UPDATE SET payload=EXCLUDED.payload,updated_at=now()
                """, conn, (NpgsqlTransaction)tx);
            cmd.Parameters.AddWithValue("acid", s.Acid);
            cmd.Parameters.Add("json", NpgsqlDbType.Jsonb).Value = JsonSerializer.Serialize(s, GatewayJson.Options);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    public async Task<bool> SetStatusAsync(string acid, string status, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            UPDATE gateway_shipments SET
              payload = jsonb_set(payload, '{status}', to_jsonb(CAST(@status AS text))),
              updated_at = now()
            WHERE acid=@acid
            """, conn);
        cmd.Parameters.AddWithValue("status", status);
        cmd.Parameters.AddWithValue("acid", acid);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task AddAuditAsync(AuditEntry entry, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO gateway_audit(id,occurred_at,acid,action,result,correlation_id,details)
            VALUES(@id,@time,@acid,@action,@result,@cid,@details)
            """, conn);
        cmd.Parameters.AddWithValue("id", entry.Id);
        cmd.Parameters.AddWithValue("time", entry.OccurredAt);
        cmd.Parameters.AddWithValue("acid", entry.Acid);
        cmd.Parameters.AddWithValue("action", entry.Action);
        cmd.Parameters.AddWithValue("result", entry.Result);
        cmd.Parameters.AddWithValue("cid", entry.CorrelationId);
        cmd.Parameters.AddWithValue("details", entry.Details);
        await cmd.ExecuteNonQueryAsync(ct);
    }
    public async Task<IReadOnlyList<AuditEntry>> AuditAsync(int take, CancellationToken ct)
    {
        var list = new List<AuditEntry>();
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT id,occurred_at,acid,action,result,correlation_id,details
            FROM gateway_audit ORDER BY occurred_at DESC LIMIT @take
            """, conn);
        cmd.Parameters.AddWithValue("take", take);
        await using var rdr = await cmd.ExecuteReaderAsync(ct);
        while (await rdr.ReadAsync(ct))
            list.Add(new AuditEntry(rdr.GetGuid(0), rdr.GetFieldValue<DateTimeOffset>(1),
                rdr.GetString(2), rdr.GetString(3), rdr.GetString(4), rdr.GetString(5), rdr.GetString(6)));
        return list;
    }
}
