using System.Text.Json;

namespace MockNafeza.Api;

// Test-only contract. D365 remains owner of payment, quota, rationing and posting.
// A successful receipt here means only that the mock accepted a reported event.
public sealed record ReleaseHoldNotice(Guid MessageId, string Acid, string HoldReference, string HoldReason, DateTimeOffset HeldAt);
// Legacy persisted fixture types: retained only to read prior local cases, never exposed or accepted by the API.
public sealed record FreeZoneDecisionNotice(Guid MessageId, string Acid, string HoldReference, string DecisionReference,
    string Decision, string TreasuryReference, decimal AmountDue, string Currency, DateTimeOffset DecidedAt);
public sealed record FreeZonePaymentNotice(Guid MessageId, string Acid, string HoldReference, string DecisionReference,
    string TreasuryReference, string PaymentReference, decimal PaidAmount, string Currency, DateTimeOffset PaidAt);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record FreeZoneCompletionNotice(Guid MessageId, string Acid, string HoldReference,
    string DecisionReference, string Decision, DateTimeOffset? CompletedAt);
public sealed record ReleaseResumeNotice(Guid MessageId, string Acid, string HoldReference, string CustomsResumeReference, DateTimeOffset ResumedAt);
public sealed record PaymentApproval(Guid MessageId, string Acid, string LegalEntity,
    string ImportPermitNumber, string ImportDeclarationNumber, string PaymentReference,
    decimal PaidAmount, string Currency, DateTimeOffset ApprovedAt);
public sealed record DiscrepancyNotice(Guid MessageId, string Acid, string CertificateNumber,
    int Revision, string Reason, List<string> Fields);
public sealed record DeductionApproval(Guid MessageId, string Acid, string CertificateNumber,
    int Revision, string ImportPermitNumber, string TransactionId, string QuotaCode,
    decimal CustomsAcceptedValue, decimal RationedValue, decimal DeductedAmount,
    decimal RemainingQuota, string Currency, DateTimeOffset ApprovedAt);
public sealed record DynamicsDeductionConfirmation(Guid MessageId, string Acid, string TransactionId,
    string? QuotaCode = null, decimal? DeductedAmount = null, string? Currency = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ApprovedAt = null);
public sealed record DeductionReviewRequest(Guid MessageId, string Acid);
public sealed record DynamicsDeductionReversal(Guid MessageId, string Acid, Guid ApprovalMessageId);
public sealed record QuotaDeductionTotal(string QuotaCode, string Currency, decimal TotalDeductedAmount);
public sealed record CertificatePublish(Guid MessageId, string Acid, string CertificateNumber,
    int Revision, string PreliminaryNumber, string Date46, string InterestedParty,
    string? CorrectionNote, decimal? UsdExchangeRateDate46 = null);
public sealed record WorkflowReceipt(Guid MessageId, string Operation, string Acid,
    string ReceiptId, DateTimeOffset ReceivedAt, string Status);
public sealed record StoredMessage(Guid MessageId, string Operation, string Acid, string Body,
    WorkflowReceipt Receipt);

public sealed class CustomsCase
{
    public string Acid { get; set; } = "";
    public ReleaseHoldNotice? ReleaseHold { get; set; }
    public FreeZoneDecisionNotice? FreeZoneDecision { get; set; }
    public FreeZonePaymentNotice? FreeZonePayment { get; set; }
    public FreeZoneCompletionNotice? FreeZoneCompletion { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public FreeZoneCompletionNotice? Completion => FreeZoneCompletion ??
        (FreeZoneDecision is { } d && FreeZonePayment is { } p ?
            new(p.MessageId,Acid,d.HoldReference,d.DecisionReference,d.Decision,p.PaidAt) : null);
    public ReleaseResumeNotice? ReleaseResume { get; set; }
    public bool ReleaseBlocked => ReleaseHold != null && ReleaseResume == null;
    public PaymentApproval? Payment { get; set; }
    public CertificatePublish? Certificate { get; set; }
    public MockShipment? CertificateSnapshot { get; set; }
    public DiscrepancyNotice? Discrepancy { get; set; }
    public DeductionApproval? Deduction { get; set; }
    public DynamicsDeductionConfirmation? DynamicsDeduction { get; set; }
    public string? DeductionReviewStatus { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasDeduction => Deduction != null || DynamicsDeduction != null;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool DeductionCompleted => HasDeduction && DeductionReviewStatus is null;
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? DeductionApprovalMessageId => DynamicsDeduction?.MessageId ?? Deduction?.MessageId;
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTimeOffset? DeductionApprovedAt => DynamicsDeduction is { } d ? d.ApprovedAt : Deduction?.ApprovedAt;
    public List<StoredMessage> Messages { get; set; } = [];
    public string Stage => DeductionReviewStatus ?? (DeductionCompleted ? "DEDUCTION_APPROVED" :
        ReleaseBlocked ? (Completion != null ? "FREE_ZONE_PROCEDURES_COMPLETED" : "CUSTOMS_RELEASE_HOLD") :
        Discrepancy != null ? "CORRECTION_REQUIRED" :
        Certificate != null ? "CERTIFICATE_PUBLISHED" :
        Payment != null ? "PAYMENT_APPROVED" : "AWAITING_PAYMENT_APPROVAL");
}

public sealed class WorkflowError(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
}

// Independent, durable single-instance mock state, separate from the shipment seed/cache.
public sealed class CustomsWorkflowStore(IConfiguration config, MockShipmentStore shipments)
{
    private readonly SemaphoreSlim mutex = new(1,1);
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string path = !string.IsNullOrWhiteSpace(config["Mock:DataFile"])
        ? Path.GetFullPath(config["Mock:DataFile"]!) + ".workflow.json"
        : Path.Combine(AppContext.BaseDirectory,"MockData","shipments.json.workflow.json");
    private Dictionary<string,CustomsCase> cases = new(StringComparer.Ordinal);
    public async Task Initialize(CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path))
            cases = JsonSerializer.Deserialize<Dictionary<string,CustomsCase>>(await File.ReadAllTextAsync(path,ct),json)
                ?? throw new InvalidOperationException("Invalid mock workflow store");
        await SeedReleaseHolds(ct);
    }
    public async Task Reset(CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        try { await Save(new(StringComparer.Ordinal),ct); await SeedReleaseHolds(ct); } finally { mutex.Release(); }
    }
    // Called on initialization or while the reset mutex is held. Seed only the
    // exact synthetic identities; never replace any existing workflow case.
    private async Task SeedReleaseHolds(CancellationToken ct)
    {
        var fixtures = new[] {
            (Acid:"9900000002026120507", Cr:"SIM-CR-2605007", Name:"شركة الشرق للأدوات المنزلية (بيانات اختبار)", Id:"007", Reason:"مراجعة مطابقة مستندات الاستيراد مع بيانات المتعامل"),
            (Acid:"9900000002026120508", Cr:"SIM-CR-2605008", Name:"شركة الدلتا للأحذية والمنتجات الجلدية (بيانات اختبار)", Id:"008", Reason:"مراجعة موقف الحصة الاستيرادية لدى المنطقة الحرة"),
            (Acid:"9900000002026120509", Cr:"SIM-CR-2605009", Name:"شركة الميناء لمستلزمات الحاسب (بيانات اختبار)", Id:"009", Reason:"استكمال مراجعة إجراءات المنطقة الحرة قبل الإفراج الجمركي")
        };
        var next=Clone(cases);
        foreach (var f in fixtures)
        {
            if(next.ContainsKey(f.Acid)) continue;
            var s=await shipments.FindAsync(f.Acid,ct);
            if(s is null || s.CommercialRegister!=f.Cr || s.ImporterName!=f.Name) continue;
            var hold=new ReleaseHoldNotice(Guid.NewGuid(),f.Acid,"SIM-HOLD-"+f.Id,f.Reason,DateTimeOffset.UtcNow);
            var receipt=new WorkflowReceipt(hold.MessageId,"CUSTOMS_RELEASE_HOLD",f.Acid,"MOCK-"+Guid.NewGuid().ToString("N"),hold.HeldAt,"ACCEPTED");
            next[f.Acid]=new CustomsCase { Acid=f.Acid,ReleaseHold=hold,
                Messages=[new StoredMessage(hold.MessageId,"CUSTOMS_RELEASE_HOLD",f.Acid,JsonSerializer.Serialize(hold,json),receipt)] };
        }
        if(next.Count!=cases.Count) await Save(next,ct);
    }
    // Project the durable D365 approval onto the current source shipment without
    // altering the immutable published certificate or duplicating persisted state.
    private MockShipment WithWorkflowStatus(MockShipment s)
    {
        // Never take approval identifiers or timestamps from imported source data.
        s.DeductionApprovalMessageId = null;
        s.DeductionApprovedAt = null;
        if (cases.TryGetValue(s.Acid, out var c))
        {
            s.DeductionApprovalMessageId = c.DeductionApprovalMessageId;
            s.DeductionApprovedAt = c.DeductionApprovedAt;
            if (c.Certificate is { } published) s.PreliminaryNumber = published.PreliminaryNumber;
            if (c.ReleaseHold is { } hold)
            {
                var completed = c.Completion;
                var draft = completed is null
                    ? c.Messages.LastOrDefault(m => m.Operation == "FREE_ZONE_DECISION_DRAFT")
                    : null;
                var decision = completed ?? (draft is null
                    ? null
                    : JsonSerializer.Deserialize<FreeZoneCompletionNotice>(draft.Body, json));
                s.ReleaseProcedure = new(hold.HoldReference,hold.HoldReason,hold.HeldAt,
                    decision?.DecisionReference,decision?.Decision,completed?.CompletedAt,c.ReleaseResume?.CustomsResumeReference,c.ReleaseResume?.ResumedAt);
            }
            // Published import data is authoritative; older certificates may not have a recorded rate.
            if (c.Certificate is { } cert && cert.UsdExchangeRateDate46.HasValue)
            {
                s.Date46 = cert.Date46;
                s.UsdExchangeRateDate46 = cert.UsdExchangeRateDate46;
            }

            if (c.DeductionReviewStatus is { } reviewStatus) s.Status = reviewStatus;
            else if (c.DeductionCompleted) s.Status = "DEDUCTED";
            else if (c.ReleaseBlocked) s.Status = c.Completion != null ? "FREE_ZONE_PROCEDURES_COMPLETED" : "CUSTOMS_RELEASE_HOLD";
        }
        if (s.Status != "SHIPMENT_RECEIVED") s.Reason = null;
        return s;
    }
    public async Task<IReadOnlyList<MockShipment>> ListShipments(CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        try { return (await shipments.ListAsync(ct)).Select(WithWorkflowStatus).ToList(); }
        finally { mutex.Release(); }
    }
    public async Task<MockShipment?> FindShipment(string acid, CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        try
        {
            var s = await shipments.FindAsync(acid, ct);
            return s is null ? null : WithWorkflowStatus(s);
        }
        finally { mutex.Release(); }
    }
    public async Task<IReadOnlyList<QuotaDeductionTotal>> ListQuotaTotals(CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        try
        {
            var dynamicsTotals = cases.Values.Select(c => c.DynamicsDeduction)
                .OfType<DynamicsDeductionConfirmation>()
                .Where(d => d.DeductedAmount.HasValue && d.QuotaCode != null && d.Currency != null)
                .Select(d => new QuotaDeductionTotal(d.QuotaCode!, d.Currency!, d.DeductedAmount!.Value));
            var historicalTotals = cases.Values.Where(c => c.DynamicsDeduction?.DeductedAmount is null)
                .Select(c => c.Deduction).OfType<DeductionApproval>()
                .Select(d => new QuotaDeductionTotal(d.QuotaCode, d.Currency, d.DeductedAmount));
            return dynamicsTotals.Concat(historicalTotals)
                .GroupBy(d => (QuotaCode: d.QuotaCode.Trim(), d.Currency))
                .OrderBy(g => g.Key.QuotaCode, StringComparer.Ordinal)
                .ThenBy(g => g.Key.Currency, StringComparer.Ordinal)
                .Select(g => new QuotaDeductionTotal(g.Key.QuotaCode, g.Key.Currency, g.Sum(d => d.TotalDeductedAmount)))
                .ToList();
        }
        finally { mutex.Release(); }
    }
    public async Task<bool> ChangeSourceStatus(string acid, string status, string? reason, CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        try
        {
            if (cases.TryGetValue(acid, out var c) && c.DeductionCompleted)
                throw new WorkflowError(409,"DEDUCTION_ALREADY_APPROVED");
            if (c?.ReleaseBlocked == true) throw new WorkflowError(409,"CUSTOMS_RELEASE_HOLD_ACTIVE");
            var updated = await shipments.ChangeStatusAsync(acid,status,reason,ct);
            if (updated && c?.DeductionReviewStatus is not null)
            {
                var next = Clone(cases);
                next[acid].DeductionReviewStatus = status;
                await Save(next,ct);
            }
            return updated;
        }
        finally { mutex.Release(); }
    }
    public async Task<bool> ChangeDeclarationParts(DeclarationPartsChange p, CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        try
        {
            if (cases.TryGetValue(p.Acid, out var c) && c.HasDeduction)
                throw new WorkflowError(409,"DEDUCTION_ALREADY_APPROVED");
            if (c?.ReleaseBlocked == true) throw new WorkflowError(409,"CUSTOMS_RELEASE_HOLD_ACTIVE");
            return await shipments.ChangeDeclarationPartsAsync(p, ct);
        }
        finally { mutex.Release(); }
    }
    public async Task<int> ImportSource(IReadOnlyList<MockShipment> batch, CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        try
        {
            if (batch.Any(s=>cases.TryGetValue(s.Acid,out var c)&&c.HasDeduction))
                throw new WorkflowError(409,"DEDUCTION_ALREADY_APPROVED");
            if (batch.Any(s=>cases.TryGetValue(s.Acid,out var c)&&c.ReleaseBlocked))
                throw new WorkflowError(409,"CUSTOMS_RELEASE_HOLD_ACTIVE");
            return await shipments.ImportAsync(batch,ct);
        }
        finally { mutex.Release(); }
    }
    public async Task<CustomsCase> Get(string acid, CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        try
        {
            await RequireShipment(acid,ct);
            return cases.TryGetValue(acid,out var c) ? Clone(c) : new CustomsCase { Acid = acid };
        }
        finally { mutex.Release(); }
    }
    public async Task<WorkflowReceipt> Apply<T>(string acid, Guid id, string operation, T payload,
        Action<CustomsCase,MockShipment> change,CancellationToken ct)
    {
        if (id == Guid.Empty) throw new WorkflowError(400,"MESSAGE_ID_REQUIRED");
        await mutex.WaitAsync(ct);
        try
        {
            var shipment = await RequireShipment(acid,ct);
            var body = JsonSerializer.Serialize(payload,json);
            var prior = cases.Values.SelectMany(c=>c.Messages).FirstOrDefault(m=>m.MessageId==id);
            if (prior != null)
            {
                if (prior.Operation != operation || prior.Acid != acid || prior.Body != body)
                    throw new WorkflowError(409,"MESSAGE_ID_CONFLICT");
                return prior.Receipt;
            }
            var next = Clone(cases);
            if (!next.TryGetValue(acid,out var c)) next[acid] = c = new CustomsCase { Acid = acid };
            change(c,shipment);
            var receipt = new WorkflowReceipt(id,operation,acid,"MOCK-"+Guid.NewGuid().ToString("N"),DateTimeOffset.UtcNow,"ACCEPTED");
            c.Messages.Add(new(id,operation,acid,body,receipt));
            await Save(next,ct);
            return receipt;
        }
        finally { mutex.Release(); }
    }
    private async Task<MockShipment> RequireShipment(string acid,CancellationToken ct)
    {
        if (!MockValidation.IsAci(acid)) throw new WorkflowError(400,"INVALID_ACI_FORMAT");
        return await shipments.FindAsync(acid,ct) ?? throw new WorkflowError(404,"ACI_NOT_FOUND");
    }
    private T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value,json),json)!;
    private async Task Save(Dictionary<string,CustomsCase> next,CancellationToken ct)
    {
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            await File.WriteAllTextAsync(tmp,JsonSerializer.Serialize(next,json),ct);
            File.Move(tmp,path,true);
            cases=next;
        }
        finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
}

public static class CustomsWorkflowEndpoints
{
    private static void Check(bool condition,string code,int status=422)
    { if(!condition) throw new WorkflowError(status,code); }
    private static bool Has(string? s,int max=200)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=max;
    private static bool Currency(string? s)=>s is {Length:3}&&s.All(c=>c is >= 'A' and <= 'Z');
    private static bool Date(DateTimeOffset t)=>t!=default;
    private static async Task<IResult> Execute(Func<Task<object>> fn)
    {
        try { return Results.Ok(await fn()); }
        catch(WorkflowError ex) { return Results.Json(new {success=false,error=ex.Message},statusCode:ex.Status); }
    }
    public static void MapCustomsWorkflow(this RouteGroupBuilder api)
    {
        api.MapGet("/workflow/import-quotas", (CustomsWorkflowStore db, CancellationToken ct) =>
            Execute(async () => new { success = true, testOnly = true, quotas = await db.ListQuotaTotals(ct) }));
        api.MapGet("/workflow/{acid}", (string acid,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>{var c=await db.Get(acid,ct);return new {success=true,testOnly=true,
                c.Acid,c.Stage,c.Payment,c.Certificate,c.Discrepancy,c.Deduction,c.DynamicsDeduction,
                c.ReleaseHold,freeZoneCompletion=c.Completion,c.ReleaseResume,c.ReleaseBlocked,
                c.DeductionCompleted,c.DeductionApprovalMessageId,c.DeductionApprovedAt,
                messages=c.Messages.Where(m=>m.Operation is not ("FREE_ZONE_PAYMENT" or "FREE_ZONE_DECISION")).Select(m=>m.Receipt)};}));
        api.MapGet("/workflow/{acid}/certificate", (string acid,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>{var c=await db.Get(acid,ct);
                Check(c.Certificate!=null&&c.CertificateSnapshot!=null,"CERTIFICATE_NOT_PUBLISHED",404);
                Check(c.Discrepancy==null,"CORRECTION_REQUIRED",409);
                Check(!c.ReleaseBlocked,"CUSTOMS_RELEASE_HOLD_ACTIVE",409);
                // Get() returns a clone: fill the preliminary number for older persisted certificates without mutating them.
                c.CertificateSnapshot!.PreliminaryNumber=c.Certificate!.PreliminaryNumber;
                return new {success=true,testOnly=true,certificate=c.Certificate,shipment=c.CertificateSnapshot};}));
        api.MapPost("/admin/workflow/release-hold",(ReleaseHoldNotice p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"CUSTOMS_RELEASE_HOLD",p,(c,s)=>{
                Check(!c.HasDeduction,"DEDUCTION_ALREADY_APPROVED",409);
                Check(c.ReleaseHold==null,"RELEASE_HOLD_ALREADY_EXISTS",409);
                Check(Has(p.HoldReference)&&Has(p.HoldReason,2000)&&Date(p.HeldAt),"INVALID_RELEASE_HOLD");
                c.ReleaseHold=p;
            },ct)));
        api.MapPost("/workflow/free-zone-completion",(FreeZoneCompletionNotice p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,
                p.CompletedAt.HasValue ? "FREE_ZONE_COMPLETION" : "FREE_ZONE_DECISION_DRAFT",p,(c,s)=>{
                Check(c.ReleaseBlocked&&c.ReleaseHold!.HoldReference==p.HoldReference,"RELEASE_HOLD_REFERENCE_MISMATCH",409);
                Check(c.Completion==null,"FREE_ZONE_ALREADY_COMPLETED",409);
                Check(Has(p.DecisionReference)&&Has(p.Decision,2000),"INVALID_FREE_ZONE_COMPLETION");
                if (p.CompletedAt is not { } completedAt) return;
                Check(Date(completedAt)&&completedAt>=c.ReleaseHold!.HeldAt,"INVALID_FREE_ZONE_COMPLETION");
                // Trust the reported ERP-approved outcome; no treasury data crosses this boundary.
                c.FreeZoneCompletion=p;
            },ct)));
        api.MapPost("/admin/workflow/release-resume",(ReleaseResumeNotice p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"CUSTOMS_RELEASE_RESUME",p,(c,s)=>{
                Check(c.ReleaseBlocked&&c.ReleaseHold!.HoldReference==p.HoldReference,"RELEASE_HOLD_REFERENCE_MISMATCH",409);
                Check(c.Completion!=null,"FREE_ZONE_COMPLETION_REQUIRED",409);
                Check(Has(p.CustomsResumeReference)&&Date(p.ResumedAt)&&p.ResumedAt>=c.Completion!.CompletedAt,"INVALID_RELEASE_RESUME");
                c.ReleaseResume=p;
            },ct)));
        api.MapPost("/workflow/payment-approval",(PaymentApproval p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"PAYMENT_APPROVAL",p,(c,s)=>{
                Check(c.Payment==null,"PAYMENT_ALREADY_APPROVED",409);
                Check(Has(p.LegalEntity,8)&&Has(p.ImportPermitNumber)&&Has(p.ImportDeclarationNumber)&&
                    Has(p.PaymentReference)&&p.PaidAmount>=0&&Currency(p.Currency)&&Date(p.ApprovedAt),"INVALID_PAYMENT_APPROVAL");
                c.Payment=p;
            },ct)));
        api.MapPost("/admin/workflow/publish-certificate",(CertificatePublish p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"CERTIFICATE_PUBLICATION",p,(c,s)=>{
                Check(!c.ReleaseBlocked,"CUSTOMS_RELEASE_HOLD_ACTIVE",409);
                Check(c.Payment!=null,"PAYMENT_APPROVAL_REQUIRED",409);
                Check(!c.HasDeduction,"DEDUCTION_ALREADY_APPROVED",409);
                Check(Has(p.CertificateNumber)&&Has(p.PreliminaryNumber)&&Has(p.InterestedParty)&&
                    DateOnly.TryParseExact(p.Date46,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None,out _),"INVALID_CERTIFICATE");
                Check(p.UsdExchangeRateDate46 is > 0,"INVALID_DATE46_USD_RATE");
                Check(s.Status=="READY_FOR_DEDUCTION"&&s.Items is {Count:>0},"SOURCE_CERTIFICATE_NOT_READY",409);
                if(c.Certificate==null) Check(p.Revision==1,"FIRST_REVISION_MUST_BE_ONE",409);
                else
                {
                    Check(c.Discrepancy!=null,"NO_OPEN_DISCREPANCY",409);
                    Check(p.CertificateNumber==c.Certificate.CertificateNumber&&p.Revision==c.Certificate.Revision+1&&
                        Has(p.CorrectionNote,2000),"INVALID_CORRECTION_REVISION",409);
                }
                s.PreliminaryNumber=p.PreliminaryNumber;
                s.Date46=p.Date46;
                s.UsdExchangeRateDate46=p.UsdExchangeRateDate46;
                c.Certificate=p;c.CertificateSnapshot=s;c.Discrepancy=null;
            },ct)));
        api.MapPost("/workflow/discrepancies",(DiscrepancyNotice p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"DISCREPANCY",p,(c,s)=>{
                Check(!c.HasDeduction,"DEDUCTION_ALREADY_APPROVED",409);
                Check(c.Certificate!=null&&c.Certificate.CertificateNumber==p.CertificateNumber&&
                    c.Certificate.Revision==p.Revision,"CERTIFICATE_REVISION_MISMATCH",409);
                Check(c.Discrepancy==null,"DISCREPANCY_ALREADY_OPEN",409);
                Check(Has(p.Reason,2000)&&p.Fields is {Count:>0 and <=50}&&p.Fields.All(x=>Has(x)),"INVALID_DISCREPANCY");
                c.Discrepancy=p;
            },ct)));
        api.MapPost("/workflow/deduction-approval",(DeductionApproval p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"DEDUCTION_APPROVAL",p,(c,s)=>{
                Check(!c.HasDeduction,"DEDUCTION_ALREADY_APPROVED",409);
                Check(!c.ReleaseBlocked,"CUSTOMS_RELEASE_HOLD_ACTIVE",409);
                Check(c.Payment!=null&&c.Certificate!=null&&c.Discrepancy==null,"CERTIFICATE_NOT_ELIGIBLE",409);
                Check(s.Status=="READY_FOR_DEDUCTION","SOURCE_CERTIFICATE_NOT_READY",409);
                Check(c.Certificate!.CertificateNumber==p.CertificateNumber&&c.Certificate.Revision==p.Revision&&
                    c.Payment!.ImportPermitNumber==p.ImportPermitNumber,"REFERENCE_MISMATCH",409);
                Check(Has(p.TransactionId)&&Has(p.QuotaCode)&&p.CustomsAcceptedValue>=0&&p.RationedValue>=0&&
                    p.DeductedAmount>=0&&p.RemainingQuota>=0&&Currency(p.Currency)&&Date(p.ApprovedAt),"INVALID_DEDUCTION_APPROVAL");
                Check(string.IsNullOrWhiteSpace(s.QuotaCode) || s.QuotaCode.Trim() == p.QuotaCode.Trim(),
                    "QUOTA_CODE_MISMATCH",409);
                c.Deduction=p;
            },ct)));
        api.MapPost("/workflow/deduction-confirmation",(DynamicsDeductionConfirmation p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"D365_DEDUCTION_CONFIRMATION",p,(c,s)=>{
                Check(Has(p.TransactionId),"INVALID_D365_TRANSACTION",400);
                Check(!p.ApprovedAt.HasValue || Date(p.ApprovedAt.Value),"INVALID_D365_APPROVED_AT");
                if (p.DeductedAmount.HasValue || p.QuotaCode != null || p.Currency != null)
                    Check(p.DeductedAmount > 0 && Has(p.QuotaCode) && Currency(p.Currency),"INVALID_D365_DEDUCTION_TOTAL");
                if(c.DynamicsDeduction is { } previous)
                {
                    Check(previous.TransactionId==p.TransactionId,"DEDUCTION_ALREADY_APPROVED",409);
                    if (previous.DeductedAmount.HasValue && p.DeductedAmount.HasValue)
                        Check(previous.DeductedAmount == p.DeductedAmount && previous.QuotaCode == p.QuotaCode &&
                            previous.Currency == p.Currency,"D365_DEDUCTION_TOTAL_MISMATCH",409);
                    if (c.DeductionReviewStatus is not null)
                        Check(c.DeductionReviewStatus=="READY_FOR_DEDUCTION","SOURCE_CERTIFICATE_NOT_READY",409);
                    if (previous.ApprovedAt.HasValue && p.ApprovedAt.HasValue)
                        Check(previous.ApprovedAt.Value == p.ApprovedAt.Value,"D365_APPROVED_AT_MISMATCH",409);
                    if (!previous.DeductedAmount.HasValue && p.DeductedAmount.HasValue)
                        c.DynamicsDeduction = p with { ApprovedAt = previous.ApprovedAt ?? p.ApprovedAt };
                    else if (!previous.ApprovedAt.HasValue && p.ApprovedAt.HasValue)
                        c.DynamicsDeduction = previous with { ApprovedAt = p.ApprovedAt };
                }
                else
                {
                    Check(!c.HasDeduction || c.DeductionReviewStatus != null,"DEDUCTION_ALREADY_APPROVED",409);
                    Check(!c.ReleaseBlocked,"CUSTOMS_RELEASE_HOLD_ACTIVE",409);
                    Check(c.Discrepancy==null,"CORRECTION_REQUIRED",409);
                    Check((c.DeductionReviewStatus ?? s.Status)=="READY_FOR_DEDUCTION","SOURCE_CERTIFICATE_NOT_READY",409);
                    c.DynamicsDeduction=p;
                }
                c.DeductionReviewStatus = null;
            },ct)));
        api.MapPost("/admin/workflow/reopen-deduction-review",(DeductionReviewRequest p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"REOPEN_DEDUCTION_REVIEW",p,(c,s)=>{
                Check(c.HasDeduction,"DEDUCTION_APPROVAL_REQUIRED",409);
                Check(!c.ReleaseBlocked,"CUSTOMS_RELEASE_HOLD_ACTIVE",409);
                c.DeductionReviewStatus = "UNDER_REVIEW";
            },ct)));
        api.MapPost("/admin/workflow/reverse-dynamics-deduction",(DynamicsDeductionReversal p,CustomsWorkflowStore db,CancellationToken ct)=>
            Execute(async()=>await db.Apply(p.Acid,p.MessageId,"D365_DEDUCTION_REVERSAL",p,(c,s)=>{
                Check(c.DeductionReviewStatus=="UNDER_REVIEW" && !c.ReleaseBlocked,"DEDUCTION_REVIEW_REQUIRED",409);
                Check(c.Deduction is null && c.DynamicsDeduction?.MessageId==p.ApprovalMessageId,
                    "D365_DEDUCTION_APPROVAL_MISMATCH",409);
                c.DynamicsDeduction=null;
            },ct)));
    }
}
