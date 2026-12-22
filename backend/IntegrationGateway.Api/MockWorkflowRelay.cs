using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IntegrationGateway.Api;

// MOCK-only integration. Routes are fixed, never taken from client-provided URLs.
// Actual NAFEZA and D365 contracts must be approved before enabling production.
public sealed class MockWorkflowRelay(HttpClient http, IConfiguration config)
{
    public async Task<IReadOnlyList<Shipment>> ListShipmentsAsync(CancellationToken ct)
    {
        var (_, body) = await Relay("/api/v1/shipments", null, ct);
        using var data = JsonDocument.Parse(body);
        if (!data.RootElement.TryGetProperty("shipments", out var rows) || rows.ValueKind != JsonValueKind.Array)
            throw new ConnectorContractException("INVALID_MOCK_RESPONSE");
        var shipments = rows.Deserialize<List<Shipment>>(GatewayJson.Options);
        if (shipments is null || shipments.Any(s => ShipmentRules.Validate(s).Count != 0)
            || shipments.Select(s => s.Acid).Distinct(StringComparer.Ordinal).Count() != shipments.Count)
            throw new ConnectorContractException("INVALID_MOCK_RESPONSE");
        return shipments;
    }

    public async Task<(int Status,string Body)> Relay(string route,JsonElement? body,CancellationToken ct)
    {
        if (!Uri.TryCreate(config["Nafeza:BaseUrl"],UriKind.Absolute,out var uri) ||
            !(uri.Scheme=="https" || (uri.Scheme=="http" && uri.IsLoopback)) ||
            !config.GetValue<bool>("Nafeza:Enabled") ||
            string.IsNullOrWhiteSpace(config["Nafeza:ApiToken"]))
            throw new ConnectorContractException("MOCK_WORKFLOW_NOT_CONFIGURED");
        using var req=new HttpRequestMessage(body.HasValue?HttpMethod.Post:HttpMethod.Get,
            new Uri(new Uri(uri.AbsoluteUri.TrimEnd('/')+"/"),route.TrimStart('/')));
        req.Headers.TryAddWithoutValidation("X-Mock-Api-Key",config["Nafeza:ApiToken"]);
        if(body.HasValue) req.Content=JsonContent.Create(body.Value);
        using var res=await http.SendAsync(req,ct);
        var status=(int)res.StatusCode;
        if(status==401||status==403||status>=500||status<200||status>=300&&status<400)
            throw new ConnectorContractException("MOCK_UPSTREAM_"+status);
        var raw=await res.Content.ReadAsStringAsync(ct);
        try
        {
            using var parsed=JsonDocument.Parse(raw);
            if(parsed.RootElement.ValueKind!=JsonValueKind.Object)
                throw new ConnectorContractException("INVALID_MOCK_RESPONSE");
        }
        catch(JsonException) { throw new ConnectorContractException("INVALID_MOCK_RESPONSE"); }
        return(status,raw);
    }
}
public static class MockWorkflowRoutes
{
    private static bool ValidAci(string? acid)=>acid!=null&&Regex.IsMatch(acid,@"\A[0-9]{1,19}\z");
    public static void MapMockWorkflow(this RouteGroupBuilder api,string mode)
    {
        api.MapGet("/workflow/import-quotas",(MockWorkflowRelay relay,IShipmentStore db,
            IConfiguration cfg,HttpContext http,CancellationToken ct)=>
            Run(mode,cfg,http,db,relay,null,"IMPORT_QUOTA_TOTALS","/api/v1/workflow/import-quotas",null,ct));
        api.MapPost("/workflow/shipment-status",(JsonElement body,MockWorkflowRelay relay,IShipmentStore db,
            IConfiguration cfg,HttpContext http,CancellationToken ct)=>
        {
            var request = body.ValueKind == JsonValueKind.Object ? body : default;
            var acid = request.ValueKind == JsonValueKind.Object && request.TryGetProperty("acid", out var a)
                && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            var status = request.ValueKind == JsonValueKind.Object && request.TryGetProperty("status", out var s)
                && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            if (status is not ("UNDER_REVIEW" or "SHIPMENT_RECEIVED"))
                return Task.FromResult<IResult>(Results.BadRequest(new { success=false, error="INVALID_STATUS" }));
            return Run(mode,cfg,http,db,relay,acid,"D365_SHIPMENT_STATUS","/api/v1/admin/status",body,ct,status);
        });
        api.MapGet("/workflow/{acid}",(string acid,MockWorkflowRelay relay,IShipmentStore db,
            IConfiguration cfg,HttpContext http,CancellationToken ct)=>
            Run(mode,cfg,http,db,relay,acid,"WORKFLOW_STATUS","/api/v1/workflow/"+Uri.EscapeDataString(acid),null,ct));
        api.MapGet("/workflow/{acid}/certificate",(string acid,MockWorkflowRelay relay,IShipmentStore db,
            IConfiguration cfg,HttpContext http,CancellationToken ct)=>
            Run(mode,cfg,http,db,relay,acid,"CERTIFICATE_LOOKUP","/api/v1/workflow/"+Uri.EscapeDataString(acid)+"/certificate",null,ct));
        foreach(var pair in new[] {("payment-approval","PAYMENT_APPROVAL"),("discrepancies","DISCREPANCY"),
            ("deduction-approval","DEDUCTION_APPROVAL"),("deduction-confirmation","D365_DEDUCTION_CONFIRMATION"),
            ("free-zone-completion","FREE_ZONE_COMPLETION")})
        {
            var route=pair.Item1;
            var action=pair.Item2;
            api.MapPost("/workflow/"+route,(JsonElement body,MockWorkflowRelay relay,IShipmentStore db,
                IConfiguration cfg,HttpContext http,CancellationToken ct)=>
            {
                string? acid=null;
                if(body.ValueKind==JsonValueKind.Object&&body.TryGetProperty("acid",out var a)&&a.ValueKind==JsonValueKind.String)
                    acid=a.GetString();
                if(action=="FREE_ZONE_COMPLETION" && (body.ValueKind!=JsonValueKind.Object || body.EnumerateObject().Any(p=>p.Name is not ("messageId" or "acid" or "holdReference" or "decisionReference" or "decision" or "completedAt"))))
                    return Task.FromResult<IResult>(Results.BadRequest(new {success=false,error="INVALID_FREE_ZONE_COMPLETION_FIELDS"}));
                var operation=action=="FREE_ZONE_COMPLETION" &&
                    (!body.TryGetProperty("completedAt",out var completedAt) || completedAt.ValueKind==JsonValueKind.Null)
                    ? "FREE_ZONE_DECISION_DRAFT" : action;
                return Run(mode,cfg,http,db,relay,acid,operation,"/api/v1/workflow/"+route,body,ct);
            });
        }
    }
    private static async Task<IResult> Run(string mode,IConfiguration cfg,HttpContext http,IShipmentStore db,
        MockWorkflowRelay relay,string? acid,string action,string route,JsonElement? body,CancellationToken ct,
        string? shipmentStatus = null)
    {
        if(mode!="MOCK")return Results.Json(new {success=false,error="MOCK_MODE_REQUIRED"},statusCode:403);
        var expected=cfg["Gateway:ApiKey"];
        if(string.IsNullOrWhiteSpace(expected)||expected.Length<20)
            return Results.Json(new {success=false,error="API_KEY_NOT_CONFIGURED"},statusCode:503);
        var a=Encoding.UTF8.GetBytes(http.Request.Headers["X-Gateway-Api-Key"].ToString());
        var b=Encoding.UTF8.GetBytes(expected);
        if(a.Length!=b.Length||!CryptographicOperations.FixedTimeEquals(a,b))return Results.Unauthorized();
        if(action!="IMPORT_QUOTA_TOTALS"&&!ValidAci(acid))
            return Results.BadRequest(new {success=false,error="INVALID_ACI_FORMAT"});
        if(body.HasValue && (!body.Value.TryGetProperty("messageId",out var id)||
            id.ValueKind!=JsonValueKind.String||!Guid.TryParse(id.GetString(),out var guid)||guid==Guid.Empty))
            return Results.BadRequest(new {success=false,error="MESSAGE_ID_REQUIRED"});
        var correlation=http.Items["CorrelationId"]?.ToString()??Guid.NewGuid().ToString("N");
        Task Log(int status)=>acid is null ? Task.CompletedTask :
            db.AddAuditAsync(new AuditEntry(Guid.NewGuid(),DateTimeOffset.UtcNow,
                acid,action,status>=200&&status<300?"ACCEPTED":"FAILED",correlation,"MOCK HTTP "+status),ct);
        try
        {
            var result=await relay.Relay(route,body,ct);
            if(shipmentStatus is not null && result.Status is >=200 and <300)
                await db.SetStatusAsync(acid!,shipmentStatus,ct);
            if((action is "DEDUCTION_APPROVAL" or "D365_DEDUCTION_CONFIRMATION") && result.Status is >=200 and <300)
                await db.SetStatusAsync(acid!,"DEDUCTED",ct);
            await Log(result.Status);
            return Results.Content(result.Body,"application/json",Encoding.UTF8,result.Status);
        }
        catch(ConnectorContractException ex)
        {
            await Log(502);return Results.Json(new {success=false,error=ex.Message},statusCode:502);
        }
        catch(HttpRequestException)
        {
            await Log(502);return Results.Json(new {success=false,error="EXTERNAL_SOURCE_UNAVAILABLE"},statusCode:502);
        }
        catch(TaskCanceledException) when(!ct.IsCancellationRequested)
        {
            await Log(504);return Results.Json(new {success=false,error="EXTERNAL_SOURCE_TIMEOUT"},statusCode:504);
        }
    }
}
