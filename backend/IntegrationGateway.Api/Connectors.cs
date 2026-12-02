using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace IntegrationGateway.Api;

public sealed class ConnectorContractException(string message) : Exception(message);
public sealed record D365ConnectionCheck(string Status, string? Error = null);

/// <summary>
/// NAFEZA adapter: intentionally disabled until the authority supplies endpoint
/// paths, authentication method, and the exact DTO contract. Do not guess them.
/// </summary>
public sealed class NafezaConnector(HttpClient http, IConfiguration config)
{
    public bool IsConfigured =>
        config.GetValue<bool>("Nafeza:Enabled") &&
        Uri.TryCreate(config["Nafeza:BaseUrl"], UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps ||
         ((config["Gateway:Mode"] ?? "").Equals("MOCK", StringComparison.OrdinalIgnoreCase)
            && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) &&
        (config["Nafeza:LookupPathTemplate"]?.Contains("{aci}") ?? false);

    public async Task<Shipment> LookupAsync(string aci, CancellationToken ct)
    {
        if (!IsConfigured) throw new ConnectorContractException("NAFEZA_CONNECTOR_NOT_CONFIGURED");
        var path = config["Nafeza:LookupPathTemplate"]!.Replace("{aci}", Uri.EscapeDataString(aci));
        if (!path.StartsWith('/') || path.StartsWith("//") || path.Contains("://"))
            throw new ConnectorContractException("NAFEZA_INVALID_ROUTE_TEMPLATE");
        var url = new Uri(new Uri(config["Nafeza:BaseUrl"]!.TrimEnd('/') + "/"), path.TrimStart('/'));
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        var token = config["Nafeza:ApiToken"];
        var scheme = config["Nafeza:AuthorizationScheme"] ?? "Bearer";
        if (!string.IsNullOrWhiteSpace(token))
        {
            var keyHeader = config["Nafeza:ApiKeyHeader"];
            if (!string.IsNullOrWhiteSpace(keyHeader)) req.Headers.TryAddWithoutValidation(keyHeader, token);
            else req.Headers.Authorization = new AuthenticationHeaderValue(scheme, token);
        }
        using var response = await http.SendAsync(req, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new ConnectorContractException("NAFEZA_ACI_NOT_FOUND");
        if (!response.IsSuccessStatusCode)
            throw new ConnectorContractException("NAFEZA_UPSTREAM_" + (int)response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync(ct);
        Shipment? shipment;
        try { shipment = JsonSerializer.Deserialize<Shipment>(raw, GatewayJson.Options); }
        catch (JsonException) { throw new ConnectorContractException("NAFEZA_PAYLOAD_MAPPING_REQUIRED"); }
        if (shipment is null || shipment.Acid != aci || ShipmentRules.Validate(shipment).Count > 0)
            throw new ConnectorContractException("NAFEZA_PAYLOAD_MAPPING_REQUIRED");
        return shipment;
    }
}

/// <summary>
/// D365 Finance & Operations client credentials to a configured custom JSON service.
/// The request contract must be aligned with the D365 X++ service team before enabling.
/// Does NOT post a quota deduction; it only forwards candidate data for D365 validation.
/// </summary>
public sealed class D365Connector(HttpClient http, IConfiguration config)
{
    private const string SessionServicePath = "/api/services/UserSessionService/AifUserSessionService/GetUserSessionInfo";
    private const string MockShipmentServicePath = "/api/services/LocalNafezaGateway/LocalNafezaShipmentService/validateShipment";

    private bool HasCredentials =>
        !string.IsNullOrWhiteSpace(config["D365:TenantId"]) &&
        !string.IsNullOrWhiteSpace(config["D365:ClientId"]) &&
        !string.IsNullOrWhiteSpace(config["D365:ClientSecret"]);

    public bool IsConfigured =>
        config.GetValue<bool>("D365:Enabled") &&
        Uri.TryCreate(config["D365:BaseUrl"], UriKind.Absolute, out var baseUrl) &&
        baseUrl.Scheme == Uri.UriSchemeHttps &&
        HasCredentials &&
        !string.Equals(config["D365:CustomServicePath"], MockShipmentServicePath, StringComparison.OrdinalIgnoreCase) &&
        (config["D365:CustomServicePath"]?.StartsWith("/api/services/", StringComparison.OrdinalIgnoreCase) ?? false);

    public async Task<D365ConnectionCheck> TestConnectionAsync(string correlationId, CancellationToken ct)
    {
        if (!config.GetValue<bool>("D365:ConnectionTestEnabled")) return new("not_configured");
        if (!HasCredentials || !Uri.TryCreate(config["D365:BaseUrl"], UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttps || origin.AbsolutePath != "/" ||
            origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0)
            return new("failed", "D365_TEST_CONFIGURATION_INVALID");

        try
        {
            var token = await GetAccessTokenAsync(origin.GetLeftPart(UriPartial.Authority), ct);
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, SessionServicePath));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("X-Correlation-ID", correlationId);
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return new("failed", "D365_SESSION_HTTP_" + (int)response.StatusCode);

            using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var verified = session.RootElement.ValueKind == JsonValueKind.Object &&
                session.RootElement.TryGetProperty("UserId", out var userId) &&
                userId.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(userId.GetString());
            return verified ? new("verified") : new("failed", "D365_SESSION_RESPONSE_INVALID");
        }
        catch (ConnectorContractException e) { return new("failed", e.Message); }
        catch (JsonException) { return new("failed", "D365_SESSION_RESPONSE_INVALID"); }
        catch (HttpRequestException) { return new("failed", "D365_UNAVAILABLE"); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new("failed", "D365_TIMEOUT"); }
    }

    private async Task<string> GetAccessTokenAsync(string resource, CancellationToken ct)
    {
        var tenant = Uri.EscapeDataString(config["D365:TenantId"]!);
        var tokenEndpoint = "https://login.microsoftonline.com/" + tenant + "/oauth2/v2.0/token";
        using var tokenReq = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = config["D365:ClientId"]!,
                ["client_secret"] = config["D365:ClientSecret"]!,
                ["grant_type"] = "client_credentials",
                ["scope"] = resource + "/.default"
            })
        };
        using var tokenResponse = await http.SendAsync(tokenReq, ct);
        if (!tokenResponse.IsSuccessStatusCode)
            throw new ConnectorContractException("D365_TOKEN_REQUEST_FAILED");
        using var tokenJson = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(ct));
        if (!tokenJson.RootElement.TryGetProperty("access_token", out var tokenValue))
            throw new ConnectorContractException("D365_TOKEN_NOT_RETURNED");
        var token = tokenValue.GetString();
        if (string.IsNullOrWhiteSpace(token)) throw new ConnectorContractException("D365_TOKEN_NOT_RETURNED");
        return token;
    }

    public async Task ValidateMockShipmentAsync(Shipment shipment, string correlationId, CancellationToken ct)
    {
        if (!config.GetValue<bool>("D365:Enabled") || !HasCredentials ||
            config["D365:CustomServicePath"] != MockShipmentServicePath ||
            !Uri.TryCreate(config["D365:BaseUrl"], UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttps || origin.AbsolutePath != "/" ||
            origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0)
            throw new ConnectorContractException("D365_MOCK_SHIPMENT_NOT_CONFIGURED");

        var token = await GetAccessTokenAsync(origin.GetLeftPart(UriPartial.Authority), ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, MockShipmentServicePath));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.TryAddWithoutValidation("X-Correlation-ID", correlationId);
        request.Content = new StringContent(JsonSerializer.Serialize(new
        {
            _acid = shipment.Acid,
            _shipmentJson = JsonSerializer.Serialize(shipment, GatewayJson.Options)
        }), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new ConnectorContractException("D365_MOCK_SHIPMENT_HTTP_" + (int)response.StatusCode);

        using var receipt = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        if (receipt.RootElement.ValueKind != JsonValueKind.String || receipt.RootElement.GetString() != shipment.Acid)
            throw new ConnectorContractException("D365_MOCK_SHIPMENT_RECEIPT_INVALID");
    }

    public async Task<int> SendAsync(Shipment shipment, string legalEntity, string operation, string correlationId, CancellationToken ct)
    {
        if (!IsConfigured) throw new ConnectorContractException("D365_CONNECTOR_NOT_CONFIGURED");
        if (!System.Text.RegularExpressions.Regex.IsMatch(legalEntity, "^[A-Za-z0-9]{1,8}$"))
            throw new ConnectorContractException("INVALID_LEGAL_ENTITY");

        var baseUrl = config["D365:BaseUrl"]!.TrimEnd('/');
        var token = await GetAccessTokenAsync(new Uri(baseUrl).GetLeftPart(UriPartial.Authority), ct);
        var path = config["D365:CustomServicePath"]!;
        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.TryAddWithoutValidation("X-Correlation-ID", correlationId);
        req.Content = new StringContent(JsonSerializer.Serialize(new
        {
            request = new
            {
                acid = shipment.Acid,
                legalEntity,
                operation,
                shipment,
                correlationId
            }
        }, GatewayJson.Options), Encoding.UTF8, "application/json");
        using var res = await http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
            throw new ConnectorContractException("D365_SERVICE_" + (int)res.StatusCode);
        return (int)res.StatusCode;
    }
}
