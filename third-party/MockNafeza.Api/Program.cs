using System.Security.Cryptography;
using System.Text;
using MockNafeza.Api;

var builder = WebApplication.CreateBuilder(args);
var key = builder.Configuration["Mock:ApiKey"];
if (string.IsNullOrWhiteSpace(key) || key.Length < 20)
    throw new InvalidOperationException("Set Mock__ApiKey to a random 20+ character secret before starting MockNafeza");
builder.Services.AddSingleton<MockShipmentStore>();
builder.Services.AddSingleton<CustomsWorkflowStore>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.Use(async (http, next) =>
{
    if (http.Request.Path.StartsWithSegments("/api/v1") &&
        http.Request.Path != "/api/v1/health")
    {
        var provided = http.Request.Headers["X-Mock-Api-Key"].ToString();
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        var expectedBytes = Encoding.UTF8.GetBytes(key);
        if (providedBytes.Length != expectedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes))
        {
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await http.Response.WriteAsJsonAsync(new { success = false, error = "MOCK_UNAUTHORIZED" });
            return;
        }
    }
    await next();
});

var db = app.Services.GetRequiredService<MockShipmentStore>();
await db.InitializeAsync(app.Lifetime.ApplicationStopping);

await app.Services.GetRequiredService<CustomsWorkflowStore>().Initialize(app.Lifetime.ApplicationStopping);
var api = app.MapGroup("/api/v1");
api.MapCustomsWorkflow();
api.MapGet("/health", () => Results.Ok(new
{
    status = "ok", system = "INDEPENDENT_NAFEZA_MOCK", mode = "TEST_ONLY",
    isRealNafeza = false, hasOwnDataStore = true
}));
api.MapGet("/shipments", async (CustomsWorkflowStore workflow, CancellationToken ct) =>
    Results.Ok(new { success = true, source = "THIRD_PARTY_MOCK", shipments = await workflow.ListShipments(ct) }));

api.MapGet("/shipments/{aci}", async Task<IResult> (string aci, CustomsWorkflowStore workflow, CancellationToken ct) =>
{
    if (!MockValidation.IsAci(aci))
        return Results.BadRequest(new { success = false, error = "INVALID_ACI_FORMAT" });
    var shipment = await workflow.FindShipment(aci, ct);
    // Return canonical raw shipment object, as a genuine external API would.
    // Gateway will deserialize and validate before caching its own copy.
    return shipment is null
        ? Results.NotFound(new { success = false, error = "ACI_NOT_FOUND", aci })
        : Results.Ok(shipment);
});

api.MapGet("/declarations/{id}", async Task<IResult> (string id, CustomsWorkflowStore workflow, CancellationToken ct) =>
{
    var s = (await workflow.ListShipments(ct)).FirstOrDefault(x => x.DeclarationNumber == id);
    return s is null ? Results.NotFound(new { success = false, error = "DECLARATION_NOT_FOUND" })
        : Results.Ok(new { success = true, s.Acid, s.DeclarationNumber, s.DeclarationYear, s.DeclarationPart2, s.DeclarationPart3, s.DeclarationPart4, s.DeclarationPart5, s.DeclarationPart6, s.PreliminaryNumber, s.CustomsAcceptedValue, s.DeductionApprovalMessageId, s.DeductionApprovedAt, s.Status, s.Reason, s.ImporterName, s.CommercialRegister, s.TaxRegistrationNumber, s.Area, s.Declarant, s.ShipmentType, s.Containers, containerCount = s.Containers.Count, s.Packages, s.PackageCount, s.Invoices, s.Date46, s.UsdExchangeRateDate46, s.Items, s.ReleaseProcedure, deductionEnabled = s.Status == "READY_FOR_DEDUCTION", deductionCompleted = s.Status == "DEDUCTED" });
});

api.MapPost("/admin/status", async Task<IResult> (MockStatusChange? change, CustomsWorkflowStore workflow, CancellationToken ct) =>
{
    if (change is null || !MockValidation.IsAci(change.Acid))
        return Results.BadRequest(new { success = false, error = "INVALID_ACI_FORMAT" });
    if (change.Status is "CUSTOMS_RELEASE_HOLD" or "FREE_ZONE_PROCEDURES_COMPLETED")
        return Results.Json(new { success = false, error = "RELEASE_WORKFLOW_REQUIRED" }, statusCode: 409);
    if (change.Status == "DEDUCTED")
        return Results.Json(new { success = false, error = "DEDUCTION_APPROVAL_REQUIRED" }, statusCode: 409);
    if (!MockValidation.IsStatus(change.Status))
        return Results.Json(new { success = false, error = "INVALID_STATUS" }, statusCode: 422);
    var reason = change.Status == "SHIPMENT_RECEIVED" ? change.Reason?.Trim() : null;
    if (change.Status == "SHIPMENT_RECEIVED" && (string.IsNullOrEmpty(reason) || reason.Length > 2000))
        return Results.Json(new { success = false, error = "INVALID_RESEND_REASON" }, statusCode: 422);
    try
    {
        var updated = await workflow.ChangeSourceStatus(change.Acid, change.Status, reason, ct);
        if (!updated) return Results.NotFound(new { success = false, error = "ACI_NOT_FOUND" });
        return Results.Ok(new { success = true, change.Acid, change.Status, reason,
            note = "Mock customs status only; no D365 deduction posted" });
    }
    catch (WorkflowError ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: ex.Status);
    }
    catch (InvalidOperationException)
    {
        return Results.Json(new { success = false, error = "DECLARATION_ITEMS_REQUIRED" }, statusCode: 422);
    }
});

api.MapPost("/admin/declaration-parts", async Task<IResult> (DeclarationPartsChange p, CustomsWorkflowStore workflow, CancellationToken ct) =>
{
    if (!MockValidation.IsAci(p.Acid)) return Results.BadRequest(new {success=false,error="INVALID_ACI_FORMAT"});
    try
    {
        if (!await workflow.ChangeDeclarationParts(p, ct))
            return Results.NotFound(new {success=false,error="ACI_NOT_FOUND"});
        return Results.Ok(new {success=true,p.Acid});
    }
    catch (WorkflowError ex) { return Results.Json(new {success=false,error=ex.Message},statusCode:ex.Status); }
});
api.MapPost("/admin/tax-registration", async Task<IResult> (MockTaxRegistrationChange? change, MockShipmentStore store, CancellationToken ct) =>
{
    if (change is null || !MockValidation.IsAci(change.Acid))
        return Results.BadRequest(new { success=false, error="INVALID_ACI_FORMAT" });
    if (change.TaxRegistrationNumber is null || !System.Text.RegularExpressions.Regex.IsMatch(change.TaxRegistrationNumber, @"\A[0-9]{9}\z"))
        return Results.Json(new { success=false, error="INVALID_TAX_REGISTRATION_NUMBER" }, statusCode:422);
    if (!await store.ChangeTaxRegistrationAsync(change.Acid,change.TaxRegistrationNumber,ct))
        return Results.NotFound(new { success=false,error="ACI_NOT_FOUND" });
    return Results.Ok(new { success=true,change.Acid,change.TaxRegistrationNumber });
});

api.MapPost("/admin/import", async Task<IResult> (MockImportRequest? body, CustomsWorkflowStore workflow, CancellationToken ct) =>
{
    var ships = body?.Shipments;
    if (ships is not { Count: > 0 and <= 100 })
        return Results.BadRequest(new { success = false, error = "IMPORT_SIZE_INVALID", expected = "1..100" });
    if (ships.Any(x => x is null) ||
        ships.Select(x => x.Acid).Distinct(StringComparer.Ordinal).Count() != ships.Count)
        return Results.Conflict(new { success = false, error = "DUPLICATE_OR_NULL_SHIPMENT" });
    if (ships.Any(x => x.ReleaseProcedure != null || x.Status is "CUSTOMS_RELEASE_HOLD" or "FREE_ZONE_PROCEDURES_COMPLETED"))
        return Results.Json(new { success = false, error = "RELEASE_WORKFLOW_REQUIRED" }, statusCode:409);
    if (ships.Any(x => x.Status == "DEDUCTED" || x.DeductionApprovalMessageId != null || x.DeductionApprovedAt != null))
        return Results.Json(new { success = false, error = "DEDUCTION_APPROVAL_REQUIRED" }, statusCode:409);
    var errors = ships.SelectMany(MockValidation.Validate).Distinct().Take(20).ToList();
    if (errors.Count > 0)
        return Results.Json(new { success = false, error = "VALIDATION_FAILED", details = errors }, statusCode: 422);
    try
    {
        var count = await workflow.ImportSource(ships, ct);
        return Results.Ok(new { success = true, imported = count, source = "THIRD_PARTY_MOCK" });
    }
    catch (WorkflowError ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: ex.Status);
    }
});

api.MapPost("/admin/reset", async Task<IResult> (MockShipmentStore store, CustomsWorkflowStore workflow, IConfiguration cfg, CancellationToken ct) =>
{
    if (!cfg.GetValue<bool>("Mock:AllowReset"))
        return Results.Json(new { success = false, error = "RESET_DISABLED" }, statusCode: 403);
    await store.ResetAsync(ct);
    await workflow.Reset(ct);
    return Results.Ok(new { success = true, restoredSeed = (await store.ListAsync(ct)).Count });
});

app.Run();
