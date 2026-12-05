namespace MockNafeza.Api;

// Independently modeled third-party contract: does not link to the Gateway project.
public sealed record ReleaseProcedureInfo(string HoldReference, string HoldReason, DateTimeOffset HeldAt,
    string? DecisionReference = null, string? Decision = null, string? TreasuryReference = null,
    decimal? AmountDue = null, string? Currency = null, DateTimeOffset? DecidedAt = null,
    string? PaymentReference = null, decimal? PaidAmount = null, DateTimeOffset? PaidAt = null,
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
    public string BillNumber { get; set; } = "";
    public string DeliveryOrder { get; set; } = "";
    public string LoadingCountry { get; set; } = "";
    public string LoadingPort { get; set; } = "";
    public string DischargePort { get; set; } = "";
    public string ShippingDate { get; set; } = "";
    public string DischargeDate { get; set; } = "";
    public List<MockContainer> Containers { get; set; } = [];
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
    public List<MockDeclarationItem> Items { get; set; } = [];
}
public sealed class MockContainer
{
    public string Number { get; set; } = "";
    public string Description { get; set; } = "";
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
public sealed record MockStatusChange(string Acid, string Status);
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
        if (string.IsNullOrWhiteSpace(s.BillNumber)) errors.Add("billNumber is required");
        if (!Statuses.Contains(s.Status)) errors.Add("unsupported status");
        if (s.InvoiceValue < 0) errors.Add("invoiceValue cannot be negative");
        if (s.Containers is null || s.Items is null) errors.Add("containers/items must be arrays");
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
