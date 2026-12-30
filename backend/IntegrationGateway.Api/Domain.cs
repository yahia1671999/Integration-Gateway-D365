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
    string? DecisionReference = null, string? Decision = null, DateTimeOffset? CompletedAt = null,
    string? CustomsResumeReference = null, DateTimeOffset? CustomsResumedAt = null);

public sealed class Shipment
{
    public string Acid { get; set; } = "";
    public string ImporterName { get; set; } = "";
    public string CommercialRegister { get; set; } = "";
    public string TaxRegistrationNumber { get; set; } = "";
    public string Consignee { get; set; } = "";
    public string Notify { get; set; } = "";
    public string ShipmentType { get; set; } = "";
    public string QuotaCode { get; set; } = "";
    public string ManifestNumber { get; set; } = "";
    // Canonical bills array, with fallback for older single-bill payloads.
    private List<BillInfo>? bills;
    public List<BillInfo> Bills
    {
        get => bills ?? (string.IsNullOrWhiteSpace(BillNumber) ? [] :
            [new BillInfo { Number = BillNumber, ManifestNumber = ManifestNumber, DeliveryOrder = DeliveryOrder, LoadingCountry = LoadingCountry, LoadingPort = LoadingPort, DischargePort = DischargePort, ShippingDate = ShippingDate, DischargeDate = DischargeDate }]);
        set => bills = value ?? [];
    }
    public int BillCount => Bills.Count;
    public void NormalizeBills()
    {
        bills = Bills;
        BillNumber = bills[0].Number;
    }
    public string BillNumber { get; set; } = "";
    public string DeliveryOrder { get; set; } = "";
    public string LoadingCountry { get; set; } = "";
    public string LoadingPort { get; set; } = "";
    public string DischargePort { get; set; } = "";
    public string ShippingDate { get; set; } = "";
    public string DischargeDate { get; set; } = "";
    public List<ContainerInfo> Containers { get; set; } = [];
    // Legacy scalar fields are retained for existing data and old consumers. The array is canonical.
    private List<InvoiceInfo>? invoices;
    public List<InvoiceInfo> Invoices
    {
        get => invoices ?? (string.IsNullOrWhiteSpace(InvoiceNumber) && InvoiceValue == 0 && string.IsNullOrWhiteSpace(Currency)
            ? [] : [new InvoiceInfo(InvoiceNumber, InvoiceValue, Currency)]);
        set => invoices = value;
    }
    public void NormalizeInvoices()
    {
        invoices = Invoices;
        var first = invoices.FirstOrDefault();
        InvoiceNumber = first?.Number ?? "";
        InvoiceValue = first?.Value ?? 0;
        Currency = first?.Currency ?? "";
    }
    public string InvoiceNumber { get; set; } = "";
    public decimal InvoiceValue { get; set; }
    public string Currency { get; set; } = "";
    // Legacy identifier remains a stable lookup key; the six components are independent source fields.
    public string DeclarationNumber { get; set; } = "";
    public int? DeclarationYear { get; set; }
    public string? DeclarationPart2 { get; set; }
    public string? DeclarationPart3 { get; set; }
    public string? DeclarationPart4 { get; set; }
    public string? DeclarationPart5 { get; set; }
    public string? DeclarationPart6 { get; set; }
    public string? PreliminaryNumber { get; set; }
    // Read-only computed value in EGP, never the rationed amount.
    public decimal CustomsAcceptedValue => Items?.Sum(x => x.FinalValue) ?? 0m;
    public Guid? DeductionApprovalMessageId { get; set; }
    public DateTimeOffset? DeductionApprovedAt { get; set; }
    public string DeclarationDate { get; set; } = "";
    public string? Date46 { get; set; }
    public decimal? UsdExchangeRateDate46 { get; set; }
    public string Area { get; set; } = "";
    public string Declarant { get; set; } = "";
    public string Commodity { get; set; } = "";
    public string Workstation { get; set; } = "";
    public decimal CustomsFee { get; set; }
    public decimal DeclaredValue { get; set; }
    public string Status { get; set; } = "NOT_READY";
    public string? Reason { get; set; }
    public ReleaseProcedureInfo? ReleaseProcedure { get; set; }
    public List<DeclarationItem> Items { get; set; } = [];
}

public sealed class BillInfo
{
    public string? BillType { get; set; }
    public string Number { get; set; } = "";
    public string? ManifestNumber { get; set; }
    public string? DeliveryOrder { get; set; }
    public string? LoadingCountry { get; set; }
    public string? LoadingPort { get; set; }
    public string? DischargePort { get; set; }
    public string? ShippingDate { get; set; }
    public string? DischargeDate { get; set; }
}
public sealed record InvoiceInfo(string Number, decimal Value, string Currency,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? BillNumber = null);
public sealed class ContainerInfo
{
    public string Number { get; set; } = "";
    public string Description { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BillNumber { get; set; }
}
public sealed class DeclarationItem
{
    public int LineNumber { get; set; }
    public string Description { get; set; } = "";
    public string HsCode { get; set; } = "";
    [System.Text.Json.Serialization.JsonConverter(typeof(ItemCategoryConverter))]
    public int? ItemCategory { get; set; }
    public decimal? ServiceFees { get; set; }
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
    private static readonly Regex AciPattern = new(@"\A[0-9]+\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> AllowedStatuses =
        ["SHIPMENT_RECEIVED", "UNDER_REVIEW", "NOT_READY", "READY_FOR_DEDUCTION", "DEDUCTED", "CUSTOMS_RELEASE_HOLD", "FREE_ZONE_PROCEDURES_COMPLETED"];

    public static bool IsValidAci(string? aci) => aci is not null && AciPattern.IsMatch(aci);
    public static List<string> Validate(Shipment? s)
    {
        var issues = new List<string>();
        if (s is null) { issues.Add("Shipment is required"); return issues; }
        if (!IsValidAci(s.Acid)) issues.Add("acid: expected nonempty ASCII digits as text");
        if (string.IsNullOrWhiteSpace(s.ImporterName)) issues.Add("importerName is required");
        if (string.IsNullOrWhiteSpace(s.CommercialRegister)) issues.Add("commercialRegister is required");
        if (s.TaxRegistrationNumber is null || (s.TaxRegistrationNumber.Length != 0 &&
            !Regex.IsMatch(s.TaxRegistrationNumber, @"\A[0-9]{9}\z")))
            issues.Add("taxRegistrationNumber: expected 9 ASCII digits as text or empty for legacy records");
        var billNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (s.Bills.Count == 0 || s.Bills.Any(b => b is null || string.IsNullOrWhiteSpace(b.Number) || !billNumbers.Add(b.Number.Trim())))
            issues.Add("bills: at least one bill with a unique nonblank number is required");
        else
            s.NormalizeBills();
        bool KnownBill(string? number) => number is null || (!string.IsNullOrWhiteSpace(number) && billNumbers.Contains(number.Trim()));
        if (s.Invoices.Any(i => i is not null && !KnownBill(i.BillNumber)) ||
            (s.Containers?.Any(c => c is not null && !KnownBill(c.BillNumber)) ?? false))
            issues.Add("billNumber references must match a bill on the same shipment");
        var parts = new string?[] { s.DeclarationPart2, s.DeclarationPart3, s.DeclarationPart4, s.DeclarationPart5, s.DeclarationPart6 };
        if (s.DeclarationYear.HasValue || parts.Any(x => x is not null))
        {
            if (s.DeclarationYear is not (>= 1000 and <= 9999) || parts.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 100))
                issues.Add("declaration: all six components are required together; four-digit year and nonblank text components");
            else if (string.IsNullOrWhiteSpace(s.DeclarationNumber))
                s.DeclarationNumber = string.Join("/", new[] { s.DeclarationYear.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) }.Concat(parts));
        }
        if (s.PreliminaryNumber is { Length: > 200 }) issues.Add("preliminaryNumber exceeds 200 characters");
        if (s.DeductionApprovalMessageId == Guid.Empty || (s.DeductionApprovedAt.HasValue && !s.DeductionApprovalMessageId.HasValue))
            issues.Add("invalid deduction approval metadata");
        if (s.Invoices.Any(i => i is null || string.IsNullOrWhiteSpace(i.Number) || i.Value < 0 || string.IsNullOrWhiteSpace(i.Currency)) ||
            s.Invoices.Select(i => i?.Number?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != s.Invoices.Count)
            issues.Add("invoices: number and currency required, value non-negative, unique number per ACI");
        if ((s.Date46 is not null || s.UsdExchangeRateDate46.HasValue) &&
            (!DateOnly.TryParseExact(s.Date46, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _) || s.UsdExchangeRateDate46 is not > 0))
            issues.Add("date46 and positive usdExchangeRateDate46 must be provided together");
        if (issues.Count == 0) s.NormalizeInvoices();
        if (!AllowedStatuses.Contains(s.Status)) issues.Add("invalid declaration status");
        if ((s.Status is "CUSTOMS_RELEASE_HOLD" or "FREE_ZONE_PROCEDURES_COMPLETED") &&
            (s.ReleaseProcedure is null || string.IsNullOrWhiteSpace(s.ReleaseProcedure.HoldReason)))
            issues.Add("releaseProcedure with hold reason is required");
        if (s.Status == "FREE_ZONE_PROCEDURES_COMPLETED" &&
            (string.IsNullOrWhiteSpace(s.ReleaseProcedure?.Decision) || s.ReleaseProcedure?.CompletedAt is null || string.IsNullOrWhiteSpace(s.ReleaseProcedure?.DecisionReference)))
            issues.Add("completed procedures require decision reference and completion timestamp");
        if (s.Containers is null || s.Containers.Any(c => c is null || string.IsNullOrWhiteSpace(c.Number) || c.Description is null) ||
            s.Containers.Select(c => c.Number.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != s.Containers.Count)
            issues.Add("containers: array required, with a unique non-empty number and a description for each container");
        if (s.Items is null) issues.Add("items cannot be null");
        if ((s.Status is "READY_FOR_DEDUCTION" or "DEDUCTED") &&
            (string.IsNullOrWhiteSpace(s.DeclarationNumber) || s.Items is not { Count: > 0 }))
            issues.Add("ready declaration requires declarationNumber and items");
        if (s.Items?.Any(i => i.ItemCategory is not (null or 1 or 2) || i.ServiceFees is < 0 || (i.ItemCategory != 1 && i.ServiceFees is > 0)) == true)
            issues.Add("invalid item category or service fees");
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
        taxRegistrationNumber = s.TaxRegistrationNumber, consignee = s.Consignee, notify = s.Notify, shipmentType = s.ShipmentType,
        quotaCode = s.QuotaCode, declarationNumber = s.DeclarationNumber,
        declarationYear = s.DeclarationYear, declarationPart2 = s.DeclarationPart2, declarationPart3 = s.DeclarationPart3, declarationPart4 = s.DeclarationPart4, declarationPart5 = s.DeclarationPart5, declarationPart6 = s.DeclarationPart6,
        preliminaryNumber = s.PreliminaryNumber, customsAcceptedValue = s.CustomsAcceptedValue,
        deductionApprovalMessageId = s.DeductionApprovalMessageId, deductionApprovedAt = s.DeductionApprovedAt,
        declarationDate = s.DeclarationDate, manifestNumber = s.ManifestNumber,
        billNumber = s.Bills.FirstOrDefault()?.Number ?? s.BillNumber, bills = s.Bills, billCount = s.BillCount, deliveryOrder = s.DeliveryOrder,
        commodity = s.Commodity, workstation = s.Workstation,
        loadingCountry = s.LoadingCountry, loadingPort = s.LoadingPort,
        dischargePort = s.DischargePort, shippingDate = s.ShippingDate,
        dischargeDate = s.DischargeDate, containers = s.Containers,
        containerCount = s.Containers.Count,
        invoices = s.Invoices, date46 = s.Date46, usdExchangeRateDate46 = s.UsdExchangeRateDate46,
        area = s.Area, declarant = s.Declarant, customsFee = s.CustomsFee,
        declaredValue = s.DeclaredValue, declarationStatus = s.Status, reason = s.Reason, releaseProcedure = s.ReleaseProcedure,
        deductionEnabled = s.Status == "READY_FOR_DEDUCTION", deductionCompleted = s.Status == "DEDUCTED", items = s.Items
    };
}

public sealed class ItemCategoryConverter : System.Text.Json.Serialization.JsonConverter<int?>
{
    public override int? Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options)
    {
        if (reader.TokenType == System.Text.Json.JsonTokenType.Null) return null;
        if (reader.TokenType == System.Text.Json.JsonTokenType.Number && reader.TryGetInt32(out var code) && code is 1 or 2) return code;
        if (reader.TokenType == System.Text.Json.JsonTokenType.String)
        {
            return reader.GetString()?.Trim() switch
            {
                null or "" => null,
                // V2.0 stored goods descriptions here. V2.1 leaves those lines unclassified.
                "أجهزة منزلية" or "ملابس" or "قطع غيار" or "أدوات منزلية" or "أحذية ومنتجات جلدية" or "مستلزمات الحاسب"
                    or "أحذية" or "منتجات جلدية" or "منسوجات" or "إلكترونيات" or "إضاءة" or "ألعاب" or "حقائب"
                    or "مفروشات" or "عدد يدوية" or "أدوات مكتبية" or "ملابس جاهزة" or "قطع غيار سيارات" => null,
                "1" or "مسموح" or "Allowed" => 1,
                "2" or "مرشد" or "Rationed" => 2,
                _ => throw new System.Text.Json.JsonException("Invalid itemCategory")
            };
        }
        throw new System.Text.Json.JsonException("Invalid itemCategory");
    }
    public override void Write(System.Text.Json.Utf8JsonWriter writer, int? value, System.Text.Json.JsonSerializerOptions options)
    {
        if (value.HasValue) writer.WriteNumberValue(value.Value); else writer.WriteNullValue();
    }
}
