using System.Text.Json;
using System.Text.RegularExpressions;

namespace IntegrationGateway.Api;

public static class GatewayJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };
    public static T Clone<T>(T data) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(data, Options), Options)
        ?? throw new InvalidOperationException("Unable to clone data");
}

public sealed record ReleaseProcedureInfo(string HoldReference, string HoldReason, DateTimeOffset HeldAt,
    string? DecisionReference = null, string? Decision = null, string? TreasuryReference = null,
    decimal? AmountDue = null, string? Currency = null, DateTimeOffset? DecidedAt = null,
    string? PaymentReference = null, decimal? PaidAmount = null, DateTimeOffset? PaidAt = null,
    string? CustomsResumeReference = null, DateTimeOffset? CustomsResumedAt = null);

public sealed class Shipment
{
    public string Acid { get; set; } = "";
    public string ImporterName { get; set; } = "";
    public string CommercialRegister { get; set; } = "";
    public string TaxRegistrationNumber { get; set; } = "";
    public string Consignee { get; set; } = "";
    public string ShipmentType { get; set; } = "";
    public string QuotaCode { get; set; } = "";
    public string ManifestNumber { get; set; } = "";
    public string BillNumber { get; set; } = "";
    public string DeliveryOrder { get; set; } = "";
    public string LoadingCountry { get; set; } = "";
    public string LoadingPort { get; set; } = "";
    public string DischargePort { get; set; } = "";
    public string ShippingDate { get; set; } = "";
    public string DischargeDate { get; set; } = "";
    public List<ContainerInfo> Containers { get; set; } = [];
    public string InvoiceNumber { get; set; } = "";
    public decimal InvoiceValue { get; set; }
    public string Currency { get; set; } = "";
    public string DeclarationNumber { get; set; } = "";
    public string DeclarationDate { get; set; } = "";
    public string Area { get; set; } = "";
    public string Declarant { get; set; } = "";
    public string Commodity { get; set; } = "";
    public string Workstation { get; set; } = "";
    public decimal CustomsFee { get; set; }
    public decimal DeclaredValue { get; set; }
    public string Status { get; set; } = "NOT_READY";
    public ReleaseProcedureInfo? ReleaseProcedure { get; set; }
    public List<DeclarationItem> Items { get; set; } = [];
}

public sealed class ContainerInfo
{
    public string Number { get; set; } = "";
    public string Description { get; set; } = "";
}
public sealed class DeclarationItem
{
    public int LineNumber { get; set; }
    public string Description { get; set; } = "";
    public string HsCode { get; set; } = "";
    public string ItemCategory { get; set; } = "";
    public decimal InvoiceValue { get; set; }
    public string Currency { get; set; } = "";
    public decimal ExchangeRate { get; set; }
    public decimal FinalValue { get; set; }
    public string OriginCountry { get; set; } = "";
}

public sealed record ImportRequest(List<Shipment> Shipments);
public sealed record ChangeStatusRequest(string Acid, string Status);
public sealed record D365SyncRequest(string Acid, string LegalEntity, string Operation);
public sealed record D365MockShipmentRequest(string Acid);
public sealed record AuditEntry(
    Guid Id, DateTimeOffset OccurredAt, string Acid,
    string Action, string Result, string CorrelationId, string Details);

public static class ShipmentRules
{
    private static readonly Regex AciPattern = new(@"\A[0-9]{19}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> AllowedStatuses =
        ["SHIPMENT_RECEIVED", "UNDER_REVIEW", "NOT_READY", "READY_FOR_DEDUCTION", "DEDUCTED", "CUSTOMS_RELEASE_HOLD", "FREE_ZONE_PROCEDURES_COMPLETED"];

    public static bool IsValidAci(string? aci) => aci is not null && AciPattern.IsMatch(aci);
    public static List<string> Validate(Shipment? s)
    {
        var issues = new List<string>();
        if (s is null) { issues.Add("Shipment is required"); return issues; }
        if (!IsValidAci(s.Acid)) issues.Add("acid: expected exactly 19 digits as text");
        if (string.IsNullOrWhiteSpace(s.ImporterName)) issues.Add("importerName is required");
        if (string.IsNullOrWhiteSpace(s.CommercialRegister)) issues.Add("commercialRegister is required");
        if (s.TaxRegistrationNumber is null || (s.TaxRegistrationNumber.Length != 0 &&
            !Regex.IsMatch(s.TaxRegistrationNumber, @"\A[0-9]{9}\z")))
            issues.Add("taxRegistrationNumber: expected 9 ASCII digits as text or empty for legacy records");
        if (string.IsNullOrWhiteSpace(s.BillNumber)) issues.Add("billNumber is required");
        if (s.InvoiceValue < 0) issues.Add("invoiceValue must be non-negative");
        if (!AllowedStatuses.Contains(s.Status)) issues.Add("invalid declaration status");
        if ((s.Status is "CUSTOMS_RELEASE_HOLD" or "FREE_ZONE_PROCEDURES_COMPLETED") &&
            (s.ReleaseProcedure is null || string.IsNullOrWhiteSpace(s.ReleaseProcedure.HoldReason)))
            issues.Add("releaseProcedure with hold reason is required");
        if (s.Status == "FREE_ZONE_PROCEDURES_COMPLETED" &&
            (string.IsNullOrWhiteSpace(s.ReleaseProcedure?.Decision) || string.IsNullOrWhiteSpace(s.ReleaseProcedure?.PaymentReference)))
            issues.Add("completed procedures require decision and payment reference");
        if (s.Containers is null) issues.Add("containers cannot be null");
        if (s.Items is null) issues.Add("items cannot be null");
        if ((s.Status is "READY_FOR_DEDUCTION" or "DEDUCTED") &&
            (string.IsNullOrWhiteSpace(s.DeclarationNumber) || s.Items is not { Count: > 0 }))
            issues.Add("ready declaration requires declarationNumber and items");
        if (s.Items is { Count: > 0 })
        {
            if (s.Items.Select(i => i.LineNumber).Distinct().Count() != s.Items.Count ||
                s.Items.Any(i => i.LineNumber < 1 || i.InvoiceValue < 0 || string.IsNullOrWhiteSpace(i.HsCode)))
                issues.Add("invalid or duplicate declaration item lines");
        }
        return issues;
    }

    public static object ToApi(Shipment s) => new
    {
        success = true, source = "DOTNET_GATEWAY", acid = s.Acid,
        importerName = s.ImporterName, commercialRegister = s.CommercialRegister,
        taxRegistrationNumber = s.TaxRegistrationNumber, consignee = s.Consignee, shipmentType = s.ShipmentType,
        quotaCode = s.QuotaCode, declarationNumber = s.DeclarationNumber,
        declarationDate = s.DeclarationDate, manifestNumber = s.ManifestNumber,
        billNumber = s.BillNumber, deliveryOrder = s.DeliveryOrder,
        commodity = s.Commodity, workstation = s.Workstation,
        loadingCountry = s.LoadingCountry, loadingPort = s.LoadingPort,
        dischargePort = s.DischargePort, shippingDate = s.ShippingDate,
        dischargeDate = s.DischargeDate, containers = s.Containers,
        containerCount = s.Containers.Count,
        invoices = new[] { new { number = s.InvoiceNumber, value = s.InvoiceValue, currency = s.Currency } },
        area = s.Area, declarant = s.Declarant, customsFee = s.CustomsFee,
        declaredValue = s.DeclaredValue, declarationStatus = s.Status, releaseProcedure = s.ReleaseProcedure,
        deductionEnabled = s.Status == "READY_FOR_DEDUCTION", deductionCompleted = s.Status == "DEDUCTED", items = s.Items
    };
}
