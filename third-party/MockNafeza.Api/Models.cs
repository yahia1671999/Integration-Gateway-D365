namespace MockNafeza.Api;

// Independently modeled third-party contract: does not link to the Gateway project.
public sealed record ReleaseProcedureInfo(string HoldReference, string HoldReason, DateTimeOffset HeldAt,
    string? DecisionReference = null, string? Decision = null, DateTimeOffset? CompletedAt = null,
    string? CustomsResumeReference = null, DateTimeOffset? CustomsResumedAt = null);

public sealed class MockShipment
{
    public string Acid { get; set; } = "";
    public string ImporterName { get; set; } = "";
    public string CommercialRegister { get; set; } = "";
    public string TaxRegistrationNumber { get; set; } = "";
    public string Consignee { get; set; } = "";
    public string ShipmentType { get; set; } = "";
    public string QuotaCode { get; set; } = "";
    public string ManifestNumber { get; set; } = "";
    // Canonical bills array, with fallback for older single-bill payloads.
    private List<MockBill>? bills;
    public List<MockBill> Bills
    {
        get => bills ?? (string.IsNullOrWhiteSpace(BillNumber) ? [] :
            [new MockBill { Number = BillNumber, ManifestNumber = ManifestNumber, DeliveryOrder = DeliveryOrder, LoadingCountry = LoadingCountry, LoadingPort = LoadingPort, DischargePort = DischargePort, ShippingDate = ShippingDate, DischargeDate = DischargeDate }]);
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
    public List<MockContainer> Containers { get; set; } = [];
    // Legacy scalar fields are retained for existing data and old consumers. The array is canonical.
    private List<MockInvoice>? invoices;
    public List<MockInvoice> Invoices
    {
        get => invoices ?? (string.IsNullOrWhiteSpace(InvoiceNumber) && InvoiceValue == 0 && string.IsNullOrWhiteSpace(Currency)
            ? [] : [new MockInvoice(InvoiceNumber, InvoiceValue, Currency)]);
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
    public List<MockDeclarationItem> Items { get; set; } = [];
}
public sealed class MockBill
{
    public string Number { get; set; } = "";
    public string? ManifestNumber { get; set; }
    public string? DeliveryOrder { get; set; }
    public string? LoadingCountry { get; set; }
    public string? LoadingPort { get; set; }
    public string? DischargePort { get; set; }
    public string? ShippingDate { get; set; }
    public string? DischargeDate { get; set; }
}
public sealed record MockInvoice(string Number, decimal Value, string Currency,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? BillNumber = null);
public sealed class MockContainer
{
    public string Number { get; set; } = "";
    public string Description { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BillNumber { get; set; }
}
public sealed class MockDeclarationItem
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
public sealed record DeclarationPartsChange(string Acid, int DeclarationYear, string DeclarationPart2, string DeclarationPart3, string DeclarationPart4, string DeclarationPart5, string DeclarationPart6);
public sealed record MockStatusChange(string Acid, string Status, string? Reason);
public sealed record MockImportRequest(List<MockShipment> Shipments);

public static class MockValidation
{
    private static readonly System.Text.RegularExpressions.Regex Acipattern =
        new(@"\A[0-9]{19}\z", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly HashSet<string> Statuses =
        ["NOT_READY", "UNDER_REVIEW", "SHIPMENT_RECEIVED", "READY_FOR_DEDUCTION"];

    public static bool IsAci(string? aci) => aci is not null && Acipattern.IsMatch(aci);

    public static IReadOnlyList<string> Validate(MockShipment? s)
    {
        var errors = new List<string>();
        if (s is null) { errors.Add("shipment is required"); return errors; }
        if (!IsAci(s.Acid)) errors.Add("acid must be 19 ASCII digits");
        if (string.IsNullOrWhiteSpace(s.ImporterName)) errors.Add("importerName is required");
        if (string.IsNullOrWhiteSpace(s.CommercialRegister)) errors.Add("commercialRegister is required");
        if (s.TaxRegistrationNumber is null || (s.TaxRegistrationNumber.Length != 0 &&
            !System.Text.RegularExpressions.Regex.IsMatch(s.TaxRegistrationNumber, @"\A[0-9]{9}\z")))
            errors.Add("taxRegistrationNumber: expected 9 ASCII digits as text or empty for legacy records");
        var billNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (s.Bills.Count == 0 || s.Bills.Any(b => b is null || string.IsNullOrWhiteSpace(b.Number) || !billNumbers.Add(b.Number.Trim())))
            errors.Add("bills: at least one bill with a unique nonblank number is required");
        else
            s.NormalizeBills();
        bool KnownBill(string? number) => number is null || (!string.IsNullOrWhiteSpace(number) && billNumbers.Contains(number.Trim()));
        if (s.Invoices.Any(i => i is not null && !KnownBill(i.BillNumber)) ||
            (s.Containers?.Any(c => c is not null && !KnownBill(c.BillNumber)) ?? false))
            errors.Add("billNumber references must match a bill on the same shipment");
        var parts = new string?[] { s.DeclarationPart2, s.DeclarationPart3, s.DeclarationPart4, s.DeclarationPart5, s.DeclarationPart6 };
        if (s.DeclarationYear.HasValue || parts.Any(x => x is not null))
        {
            if (s.DeclarationYear is not (>= 1000 and <= 9999) || parts.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 100))
                errors.Add("declaration: all six components are required together; four-digit year and nonblank text components");
            else if (string.IsNullOrWhiteSpace(s.DeclarationNumber))
                s.DeclarationNumber = string.Join("/", new[] { s.DeclarationYear.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) }.Concat(parts));
        }
        if (s.PreliminaryNumber is { Length: > 200 }) errors.Add("preliminaryNumber exceeds 200 characters");
        if (s.DeductionApprovalMessageId == Guid.Empty || (s.DeductionApprovedAt.HasValue && !s.DeductionApprovalMessageId.HasValue))
            errors.Add("invalid deduction approval metadata");
        if (!Statuses.Contains(s.Status)) errors.Add("unsupported status");
        if (s.Invoices.Any(i => i is null || string.IsNullOrWhiteSpace(i.Number) || i.Value < 0 || string.IsNullOrWhiteSpace(i.Currency)) ||
            s.Invoices.Select(i => i?.Number?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != s.Invoices.Count)
            errors.Add("invoices: number and currency required, value non-negative, unique number per ACI");
        if ((s.Date46 is not null || s.UsdExchangeRateDate46.HasValue) &&
            (!DateOnly.TryParseExact(s.Date46, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _) || s.UsdExchangeRateDate46 is not > 0))
            errors.Add("date46 and positive usdExchangeRateDate46 must be provided together");
        if (errors.Count == 0) s.NormalizeInvoices();
        if (s.Containers is null || s.Containers.Any(c => c is null || string.IsNullOrWhiteSpace(c.Number) || c.Description is null) ||
            s.Containers.Select(c => c.Number.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != s.Containers.Count)
            errors.Add("containers: array required, with a unique non-empty number and a description for each container");
        if (s.Items is null) errors.Add("items must be an array");
        if (s.Items is not null && (
            s.Items.Any(x => x.LineNumber <= 0 || string.IsNullOrWhiteSpace(x.HsCode) || x.InvoiceValue < 0)
            || s.Items.Select(x => x.LineNumber).Distinct().Count() != s.Items.Count))
            errors.Add("invalid declaration items");
        if (s.Status == "READY_FOR_DEDUCTION" &&
            (string.IsNullOrWhiteSpace(s.DeclarationNumber) || s.Items is not { Count: > 0 }))
            errors.Add("ready status requires declarationNumber and at least one item");
        return errors;
    }
    public static bool IsStatus(string? status) => status is not null && Statuses.Contains(status);
}

public sealed record MockTaxRegistrationChange(string Acid, string TaxRegistrationNumber);
