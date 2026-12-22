using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IntegrationGateway.Api;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var mode = (config["Gateway:Mode"] ?? "SIMULATION").ToUpperInvariant();
var persistence = (config["Gateway:Persistence"] ?? "Memory").ToUpperInvariant();
var authMode = config["Auth:Mode"] ?? "ApiKey";
if (mode is not ("SIMULATION" or "MOCK" or "LIVE")) throw new InvalidOperationException("Gateway mode must be SIMULATION, MOCK or LIVE");
if (persistence is not ("MEMORY" or "POSTGRES")) throw new InvalidOperationException("Storage must be Memory or Postgres");
if (mode == "LIVE")
{
    if (persistence != "POSTGRES") throw new InvalidOperationException("LIVE requires PostgreSQL persistence");
    if (!authMode.Equals("Entra", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("LIVE requires Entra JWT bearer authentication");
    if (string.IsNullOrWhiteSpace(config["Auth:Authority"]) || string.IsNullOrWhiteSpace(config["Auth:Audience"]))
        throw new InvalidOperationException("LIVE requires Auth:Authority and Auth:Audience");
    if (!config.GetValue<bool>("Nafeza:Enabled") || !config.GetValue<bool>("D365:Enabled"))
        throw new InvalidOperationException("LIVE requires both connectors enabled by configuration");
}

builder.Services.AddOpenApi();
builder.Services.AddHttpClient<MockWorkflowRelay>(c=>c.Timeout=TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler { AllowAutoRedirect=false });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Gateway.Sync", policy =>
        policy.RequireAssertion(ctx => HasPermission(ctx.User, "Gateway.Sync")));
    options.AddPolicy("Gateway.Audit", policy =>
        policy.RequireAssertion(ctx => HasPermission(ctx.User, "Gateway.Audit")));
});
if (mode == "LIVE")
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(o =>
        {
            o.Authority = config["Auth:Authority"];
            o.Audience = config["Auth:Audience"];
            o.RequireHttpsMetadata = true;
            o.TokenValidationParameters.ValidateIssuer = true;
            o.TokenValidationParameters.ValidateAudience = true;
            o.TokenValidationParameters.ValidateLifetime = true;
        });
}

builder.Services.AddCors(o => o.AddPolicy("GatewayFrontend", p =>
{
    var origins = config.GetSection("Gateway:AllowedOrigins").Get<string[]>() ?? [];
    if (origins.Length > 0) p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
}));
builder.Services.AddHttpClient<NafezaConnector>(c => c.Timeout = TimeSpan.FromSeconds(25));
builder.Services.AddHttpClient<D365Connector>(c => c.Timeout = TimeSpan.FromSeconds(30));
if (persistence == "POSTGRES")
{
    var conn = config.GetConnectionString("GatewayDatabase");
    if (string.IsNullOrWhiteSpace(conn)) throw new InvalidOperationException("ConnectionStrings:GatewayDatabase required");
    builder.Services.AddSingleton(NpgsqlDataSource.Create(conn));
    builder.Services.AddSingleton<IShipmentStore, PostgresShipmentStore>();
}
else
{
    builder.Services.AddSingleton<IShipmentStore, MemoryShipmentStore>();
}

var app = builder.Build();
app.UseExceptionHandler(err =>
{
    err.Run(async context =>
    {
        context.Response.StatusCode = 500;
        await context.Response.WriteAsJsonAsync(new { success = false, error = "INTERNAL_ERROR" });
    });
});
app.UseCors("GatewayFrontend");
if (mode == "LIVE") app.UseAuthentication();
app.UseAuthorization();
app.Use(async (ctx, next) =>
{
    var header = ctx.Request.Headers["X-Correlation-ID"].ToString();
    var cid = header.Length is > 0 and <= 100 &&
              header.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
        ? header : Guid.NewGuid().ToString("N");
    ctx.Items["CorrelationId"] = cid;
    ctx.Response.Headers["X-Correlation-ID"] = cid;
    await next(ctx);
});
if (mode == "MOCK" && !app.Services.GetRequiredService<NafezaConnector>().IsConfigured)
    throw new InvalidOperationException("MOCK requires Nafeza:Enabled with HTTPS or loopback HTTP mock URL and a valid API key");
if (mode == "LIVE" &&
    (!app.Services.GetRequiredService<NafezaConnector>().IsConfigured ||
     !app.Services.GetRequiredService<D365Connector>().IsConfigured))
    throw new InvalidOperationException("LIVE requires complete HTTPS connector configuration and approved contracts");
await app.Services.GetRequiredService<IShipmentStore>().InitializeAsync(app.Lifetime.ApplicationStopping);
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapGet("/", () => Results.Redirect("/api/v1/health")).ExcludeFromDescription();

var api = app.MapGroup("/api/v1");
api.MapGet("/health", (IConfiguration c) => Results.Ok(new
{
    status = "ok", backend = "ASP.NET Core 9", mode,
    persistence = persistence == "POSTGRES" ? "Postgres" : "Memory",
    nafezaConnected = false, d365Connected = false,
    thirdPartyMockMode = mode == "MOCK",
    nafezaConfigured = c.GetValue<bool>("Nafeza:Enabled"),
    d365Configured = c.GetValue<bool>("D365:Enabled"),
    persistentServerStorage = persistence == "POSTGRES"
}));

var endpoints = mode == "LIVE"
    ? app.MapGroup("/api/v1").RequireAuthorization()
    : api;

endpoints.MapMockWorkflow(mode);

// Read-only diagnostic: prove the caller key and the actual external lookup path.
endpoints.MapGet("/integration/connection-test", async Task<IResult> (
    string? acid, IConfiguration c, HttpContext http, NafezaConnector nafeza, D365Connector d365, CancellationToken ct) =>
{
    http.Response.Headers["Cache-Control"] = "no-store";
    if (mode != "MOCK") return Results.Json(new { success=false, error="MOCK_MODE_REQUIRED" },statusCode:403);
    if (RequireDemoKey(http,c) is { } denied) return denied;
    var correlationId = http.Items["CorrelationId"]?.ToString() ?? http.TraceIdentifier;
    if (!ShipmentRules.IsValidAci(acid))
        return Results.BadRequest(new { success=false, gatewayAuthenticated=true, error="INVALID_ACID_FORMAT", correlationId });
    try
    {
        var shipment = await nafeza.LookupAsync(acid!,ct);
        var dynamics = await d365.TestConnectionAsync(correlationId, ct);
        return Results.Ok(new { success=true, gatewayAuthenticated=true, mockLookupVerified=true,
            mode, acid=shipment.Acid, source="THIRD_PARTY_MOCK", d365=dynamics, correlationId, checkedAt=DateTimeOffset.UtcNow });
    }
    catch (ConnectorContractException ex)
    {
        return Results.Json(new { success=false, gatewayAuthenticated=true, mockLookupVerified=false,
            error=ex.Message, correlationId },statusCode:ex.Message=="NAFEZA_ACI_NOT_FOUND"?404:502);
    }
    catch (HttpRequestException)
    {
        return Results.Json(new { success=false, gatewayAuthenticated=true, mockLookupVerified=false,
            error="EXTERNAL_SOURCE_UNAVAILABLE", correlationId },statusCode:502);
    }
    catch (TaskCanceledException) when (!ct.IsCancellationRequested)
    {
        return Results.Json(new { success=false, gatewayAuthenticated=true, mockLookupVerified=false,
            error="EXTERNAL_SOURCE_TIMEOUT", correlationId },statusCode:504);
    }
});

endpoints.MapGet("/shipments", async (IShipmentStore db, MockWorkflowRelay relay, CancellationToken ct) =>
{
    if (mode != "MOCK")
        return Results.Ok(new { success = true, mode, shipments = await db.ListAsync(ct) });

    try
    {
        var shipments = await relay.ListShipmentsAsync(ct);
        await db.UpsertAsync(shipments, ct);
        return Results.Ok(new { success = true, mode, shipments });
    }
    catch (Exception ex) when (ex is ConnectorContractException or HttpRequestException or JsonException)
    {
        return Results.Json(new { success = false, error = "MOCK_UNAVAILABLE" }, statusCode: 502);
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
        return Results.Json(new { success = false, error = "EXTERNAL_SOURCE_TIMEOUT" }, statusCode: 504);
    }
});

endpoints.MapGet("/shipments/{acid}", async Task<IResult> (
    string acid, IShipmentStore db, NafezaConnector nafeza, HttpContext http, CancellationToken ct) =>
{
    if (!ShipmentRules.IsValidAci(acid))
        return Results.BadRequest(new { success = false, error = "INVALID_ACID_FORMAT", message = "ACI must be exactly 19 digits" });
    try
    {
        Shipment? shipment;
        if (mode is "LIVE" or "MOCK")
        {
            shipment = await nafeza.LookupAsync(acid, ct);
            await db.UpsertAsync([shipment], ct);
        }
        else shipment = await db.FindAsync(acid, ct);
        if (shipment is null)
            return Results.NotFound(new { success = false, error = "ACID_NOT_FOUND", acid });
        await Audit(db, http, acid, "ACID_LOOKUP", "SUCCESS", "Lookup succeeded", ct);
        return Results.Ok(ShipmentRules.ToApi(shipment));
    }
    catch (ConnectorContractException e)
    {
        await Audit(db, http, acid, "ACID_LOOKUP", "FAILED", e.Message, ct);
        if (e.Message == "NAFEZA_ACI_NOT_FOUND")
            return Results.NotFound(new { success = false, error = "ACID_NOT_FOUND", acid });
        return Results.Json(new { success = false, error = e.Message }, statusCode: 502);
    }
    catch (HttpRequestException)
    {
        await Audit(db, http, acid, "ACID_LOOKUP", "FAILED", "EXTERNAL_SOURCE_UNAVAILABLE", ct);
        return Results.Json(new { success = false, error = "EXTERNAL_SOURCE_UNAVAILABLE" }, statusCode: 502);
    }
    catch (TaskCanceledException) when (!ct.IsCancellationRequested)
    {
        await Audit(db, http, acid, "ACID_LOOKUP", "FAILED", "EXTERNAL_SOURCE_TIMEOUT", ct);
        return Results.Json(new { success = false, error = "EXTERNAL_SOURCE_TIMEOUT" }, statusCode: 504);
    }
});

endpoints.MapGet("/declarations/{id}", async Task<IResult> (string id, IShipmentStore db, MockWorkflowRelay relay, CancellationToken ct) =>
{
    IReadOnlyList<Shipment> rows;
    try { rows = mode == "MOCK" ? await relay.ListShipmentsAsync(ct) : await db.ListAsync(ct); }
    catch (Exception ex) when (ex is ConnectorContractException or HttpRequestException or JsonException)
    { return Results.Json(new { success=false,error="MOCK_UNAVAILABLE" },statusCode:502); }
    var item = rows.FirstOrDefault(s => s.DeclarationNumber == id);
    return item is null
        ? Results.NotFound(new { success = false, error = "DECLARATION_NOT_FOUND" })
        : Results.Ok(new { success = true, item.Acid, item.DeclarationNumber, item.DeclarationYear, item.DeclarationPart2, item.DeclarationPart3, item.DeclarationPart4, item.DeclarationPart5, item.DeclarationPart6, item.PreliminaryNumber, item.CustomsAcceptedValue, item.DeductionApprovalMessageId, item.DeductionApprovedAt, item.Status,
            item.ImporterName, item.CommercialRegister, item.TaxRegistrationNumber,
            item.Area, item.Declarant, item.ShipmentType, item.Containers, containerCount = item.Containers.Count, item.Packages, item.PackageCount, item.Invoices, item.Date46, item.UsdExchangeRateDate46, item.Items, item.Reason, item.ReleaseProcedure,
            deductionEnabled = item.Status == "READY_FOR_DEDUCTION", deductionCompleted = item.Status == "DEDUCTED" });
});

endpoints.MapPost("/simulator/import", async Task<IResult> (
    ImportRequest? request, IShipmentStore db, IConfiguration c, HttpContext http, CancellationToken ct) =>
{
    if (mode != "SIMULATION") return Results.Json(new { error = "SIMULATOR_DISABLED" }, statusCode: 403);
    if (RequireDemoKey(http, c) is { } denied) return denied;
    var items = request?.Shipments;
    if (items is not { Count: > 0 and <= 100 })
        return Results.BadRequest(new { error = "IMPORT_SIZE_INVALID", allowed = "1..100" });
    if (items.Select(x => x?.Acid).Distinct().Count() != items.Count)
        return Results.Conflict(new { error = "DUPLICATE_ACID_IN_BATCH" });
    if (items.Any(s => s?.ReleaseProcedure != null || s?.Status is "CUSTOMS_RELEASE_HOLD" or "FREE_ZONE_PROCEDURES_COMPLETED"))
        return Results.Conflict(new { error = "RELEASE_WORKFLOW_REQUIRED" });
    if (items.Any(s => s?.Status == "DEDUCTED" || s?.DeductionApprovalMessageId != null || s?.DeductionApprovedAt != null))
        return Results.Conflict(new { error = "DEDUCTION_APPROVAL_REQUIRED" });
    var issues = items.SelectMany(s => ShipmentRules.Validate(s)).Distinct().Take(25).ToArray();
    if (issues.Length > 0) return Results.Json(new { error = "VALIDATION_FAILED", issues }, statusCode: 422);
    await db.UpsertAsync(items, ct);
    await Audit(db, http, string.Join(",", items.Select(s => s.Acid).Take(3)), "SIMULATOR_IMPORT",
        "SUCCESS", "Imported " + items.Count + " simulated shipments", ct);
    return Results.Ok(new { success = true, imported = items.Count });
});

endpoints.MapPost("/simulator/status", async Task<IResult> (
    ChangeStatusRequest request, IShipmentStore db, IConfiguration c, HttpContext http, CancellationToken ct) =>
{
    if (mode != "SIMULATION") return Results.Json(new { error = "SIMULATOR_DISABLED" }, statusCode: 403);
    if (RequireDemoKey(http, c) is { } denied) return denied;
    if (!ShipmentRules.IsValidAci(request.Acid))
        return Results.BadRequest(new { error = "INVALID_ACID_FORMAT" });
    if (request.Status is not ("NOT_READY" or "UNDER_REVIEW" or "READY_FOR_DEDUCTION" or "SHIPMENT_RECEIVED"))
        return Results.Json(new { error = "INVALID_STATUS", note = "DEDUCTED can only be posted in Dynamics" }, statusCode: 422);
    var shipment = await db.FindAsync(request.Acid, ct);
    if (shipment is null) return Results.NotFound(new { error = "ACID_NOT_FOUND" });
    if (request.Status == "READY_FOR_DEDUCTION" &&
        (string.IsNullOrWhiteSpace(shipment.DeclarationNumber) || shipment.Items.Count == 0))
        return Results.Json(new { error = "DECLARATION_ITEMS_REQUIRED" }, statusCode: 422);
    await db.SetStatusAsync(request.Acid, request.Status, ct);
    await Audit(db, http, request.Acid, "SIMULATOR_STATUS", "SUCCESS", request.Status, ct);
    return Results.Ok(new { success = true, acid = request.Acid, declarationStatus = request.Status,
        deductionEnabled = request.Status == "READY_FOR_DEDUCTION" });
});

var auditEndpoint = endpoints.MapGet("/integration/logs", async Task<IResult> (
    int? take, IShipmentStore db, IConfiguration c, HttpContext http, CancellationToken ct) =>
{
    if (mode != "LIVE" && RequireDemoKey(http, c) is { } denied) return denied;
    return Results.Ok(new { success = true, logs = await db.AuditAsync(Math.Clamp(take ?? 100, 1, 500), ct) });
});

// Test-only D365 mapping preview: shows the proposed X++ payload but never forwards it.
// Requires the configured Gateway demo key and a previously looked-up shipment.
endpoints.MapPost("/integration/d365/preview", async Task<IResult> (
    D365SyncRequest request, IShipmentStore db, NafezaConnector nafeza, IConfiguration c, HttpContext http, CancellationToken ct) =>
{
    if (mode == "LIVE") return Results.Json(new { error = "PREVIEW_DISABLED_IN_LIVE" }, statusCode: 403);
    if (RequireDemoKey(http, c) is { } denied) return denied;
    if (!ShipmentRules.IsValidAci(request.Acid))
        return Results.BadRequest(new { error = "INVALID_ACID_FORMAT" });
    if (request.Operation is not ("SHIPMENT" or "DECLARATION_READY"))
        return Results.BadRequest(new { error = "UNSUPPORTED_OPERATION" });
    if (!System.Text.RegularExpressions.Regex.IsMatch(request.LegalEntity ?? "", "^[A-Za-z0-9]{1,8}$"))
        return Results.BadRequest(new { error = "INVALID_LEGAL_ENTITY" });
    Shipment? shipment;
    try { shipment = mode == "MOCK" ? await nafeza.LookupAsync(request.Acid,ct) : await db.FindAsync(request.Acid, ct); }
    catch (ConnectorContractException ex) { return Results.Json(new {error=ex.Message},statusCode:ex.Message=="NAFEZA_ACI_NOT_FOUND"?404:502); }
    catch (HttpRequestException) { return Results.Json(new {error="EXTERNAL_SOURCE_UNAVAILABLE"},statusCode:502); }
    if (shipment is null) return Results.NotFound(new { error = "SHIPMENT_NOT_CACHED" });
    if (request.Operation == "DECLARATION_READY" && shipment.Status != "READY_FOR_DEDUCTION")
        return Results.Conflict(new { error = "NOT_READY_FOR_DEDUCTION" });
    var correlationId = http.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
    await Audit(db, http, request.Acid, "D365_MAPPING_PREVIEW", "SUCCESS", request.Operation, ct);
    return Results.Ok(new
    {
        success = true, previewOnly = true, forwarded = false, deductionPerformed = false,
        note = "Proposed X++ service contract only. Dynamics has not received this payload.",
        request = new { acid = shipment.Acid, legalEntity = request.LegalEntity,
            operation = request.Operation, shipment, correlationId }
    });
});

endpoints.MapPost("/integration/d365/mock-shipment", async Task<IResult> (
    D365MockShipmentRequest request, NafezaConnector nafeza, D365Connector d365, IShipmentStore db,
    IConfiguration config, HttpContext http, CancellationToken ct) =>
{
    if (mode != "MOCK") return Results.Json(new { error = "MOCK_MODE_REQUIRED" }, statusCode: 403);
    if (RequireDemoKey(http, config) is { } denied) return denied;
    if (!ShipmentRules.IsValidAci(request.Acid)) return Results.BadRequest(new { error = "INVALID_ACI_FORMAT" });
    var correlationId = http.Items["CorrelationId"]?.ToString() ?? http.TraceIdentifier;
    try
    {
        var shipment = await nafeza.LookupAsync(request.Acid, ct);
        await d365.ValidateMockShipmentAsync(shipment, correlationId, ct);
        await Audit(db, http, shipment.Acid, "D365_MOCK_SHIPMENT", "ACCEPTED", "Dynamics verified shipment ACI", ct);
        return Results.Ok(new { success = true, acid = shipment.Acid, dynamicsValidated = true, deductionPerformed = false, correlationId });
    }
    catch (ConnectorContractException e)
    {
        var status = e.Message switch { "NAFEZA_ACI_NOT_FOUND" => 404, "D365_MOCK_SHIPMENT_NOT_CONFIGURED" => 503, _ => 502 };
        return Results.Json(new { error = e.Message, correlationId }, statusCode: status);
    }
    catch (JsonException) { return Results.Json(new { error = "D365_MOCK_SHIPMENT_RECEIPT_INVALID", correlationId }, statusCode: 502); }
    catch (HttpRequestException) { return Results.Json(new { error = "EXTERNAL_SOURCE_UNAVAILABLE", correlationId }, statusCode: 502); }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
        return Results.Json(new { error = "EXTERNAL_SOURCE_TIMEOUT", correlationId }, statusCode: 504);
    }
});

var syncEndpoint = endpoints.MapPost("/integration/d365/sync", async Task<IResult> (
    D365SyncRequest request, IShipmentStore db, D365Connector d365, HttpContext http, CancellationToken ct) =>
{
    if (mode != "LIVE") return Results.Json(new { error = "LIVE_MODE_REQUIRED" }, statusCode: 409);
    if (!d365.IsConfigured) return Results.Json(new { error = "D365_CONNECTOR_NOT_CONFIGURED" }, statusCode: 503);
    if (!ShipmentRules.IsValidAci(request.Acid))
        return Results.BadRequest(new { error = "INVALID_ACID_FORMAT" });
    if (request.Operation is not ("SHIPMENT" or "DECLARATION_READY"))
        return Results.BadRequest(new { error = "UNSUPPORTED_OPERATION" });
    var shipment = await db.FindAsync(request.Acid, ct);
    if (shipment is null) return Results.NotFound(new { error = "ACID_NOT_FOUND" });
    if (request.Operation == "DECLARATION_READY" && shipment.Status != "READY_FOR_DEDUCTION")
        return Results.Conflict(new { error = "NOT_READY_FOR_DEDUCTION" });
    try
    {
        var code = await d365.SendAsync(shipment, request.LegalEntity,
            request.Operation, http.Items["CorrelationId"]!.ToString()!, ct);
        await Audit(db, http, request.Acid, "D365_SYNC", "ACCEPTED", "HTTP " + code, ct);
        return Results.Ok(new { success = true, forwarded = true, d365HttpStatus = code,
            deductionPerformed = false, correlationId = http.Items["CorrelationId"] });
    }
    catch (ConnectorContractException e)
    {
        await Audit(db, http, request.Acid, "D365_SYNC", "FAILED", e.Message, ct);
        return Results.Json(new { success = false, error = e.Message }, statusCode: 502);
    }
});

if (mode == "LIVE")
{
    auditEndpoint.RequireAuthorization("Gateway.Audit");
    syncEndpoint.RequireAuthorization("Gateway.Sync");
}
app.Run();

static IResult? RequireDemoKey(HttpContext http, IConfiguration config)
{
    var expected = config["Gateway:ApiKey"];
    if (string.IsNullOrWhiteSpace(expected) || expected.Length < 20)
        return Results.Json(new { error = "API_KEY_NOT_CONFIGURED" }, statusCode: 503);
    var actual = http.Request.Headers["X-Gateway-Api-Key"].ToString();
    var a = Encoding.UTF8.GetBytes(actual);
    var b = Encoding.UTF8.GetBytes(expected);
    return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b)
        ? null : Results.Unauthorized();
}

static Task Audit(IShipmentStore db, HttpContext http, string acid, string action,
    string result, string detail, CancellationToken ct) =>
    db.AddAuditAsync(new AuditEntry(Guid.NewGuid(), DateTimeOffset.UtcNow,
        acid, action, result, http.Items["CorrelationId"]?.ToString() ?? "", detail), ct);

static bool HasPermission(System.Security.Claims.ClaimsPrincipal user, string permission) =>
    user.Claims.Any(c =>
        (c.Type is "roles" or "role" or System.Security.Claims.ClaimTypes.Role
            && c.Value == permission) ||
        (c.Type == "scp" && c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(permission)));
