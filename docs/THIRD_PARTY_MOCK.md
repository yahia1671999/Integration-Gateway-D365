# Independent NAFEZA Third-Party Mock — Deployment and End-to-End Test
**Document:** NAF-MOCK-001 • **Date:** 2026-12-01 • **Status:** Integration Test Only

> `MockNafeza.Api` is a separate executable and data store for fictional shipments. The local Dynamics development environment can read those shipments through `IntegrationGateway.Api`.

## Architecture

```text
[Independent Mock NAFEZA API + mock admin portal] Port 5090
   own MockData/shipments.json; X-Mock-Api-Key
         │ HTTP GET /api/v1/shipments/{aci}
         ▼
[ASP.NET Core Gateway] Port 5080, Gateway__Mode=MOCK
   validates Shipment C# DTO, caches fetched response, records audit
         │ same-origin /api/v1/* reverse proxy
         ▼
[Next.js Gateway Portal] Port 3000
   search ACI, see fresh customs status, see logs
         │
         ▼
[POST /api/v1/integration/d365/preview]
   returns proposed D365 X++ JSON request; NO real D365 POST
```

All three applications are independent processes. The mock service has its own seed and writable test data file. Gateway `MOCK` mode starts with an **empty** data store; shipment records are cached only after a real HTTP lookup against the separate mock service.

## 1. Requirements
- Windows PowerShell 7 or 5.1, Git
- .NET 9 SDK for both API projects
- Node.js 22 or compatible LTS
- Three PowerShell windows, three ports: 5090, 5080, 3000

Clone the repository once:

```powershell
git clone https://github.com/yahia1671999/Integration-Gateway-D365.git
cd Integration-Gateway-D365
```

Open `backend/IntegrationGateway.sln` in Visual Studio to build both APIs. In Development, the projects also load their own ASP.NET Core User Secrets. The settings below use environment variables, which take precedence over User Secrets.

## 2. PowerShell window A — source system (Independent NAFEZA Mock)

From the repository root:

```powershell
$env:Mock__ApiKey="USE-YOUR-OWN-RANDOM-SECRET-AT-LEAST-20-CHARS"
dotnet run --project third-party/MockNafeza.Api/MockNafeza.Api.csproj --urls http://127.0.0.1:5090
```

Open the separate administration UI: **http://localhost:5090**.
Enter the mock API key, click **اتصال وعرض الشحنات**, select an ACI, change the status and save.

Local data is persisted under the mock service output directory `MockData/shipments.json` unless `Mock__DataFile` is provided to point to a separate file. Use this override for stable test files:
```powershell
$env:Mock__DataFile="C:\Projects\MockNafezaData\shipments.json"
```

Do not check this local data file into Git. The `/admin/reset` endpoint reverts the mock data to the six fictional seed shipments; protect the API key.

## 3. PowerShell window B — .NET Integration Gateway

Use exactly the **same mock API key** configured in window A:

```powershell
$env:Gateway__Mode="MOCK"
$env:Gateway__Persistence="Memory"
$env:Gateway__ApiKey="ANOTHER-RANDOM-GATEWAY-SECRET-20-PLUS-CHARS"
$env:Nafeza__Enabled="true"
$env:Nafeza__BaseUrl="http://127.0.0.1:5090"
$env:Nafeza__LookupPathTemplate="/api/v1/shipments/{aci}"
$env:Nafeza__ApiKeyHeader="X-Mock-Api-Key"
$env:Nafeza__ApiToken="USE-YOUR-OWN-RANDOM-SECRET-AT-LEAST-20-CHARS"

dotnet run --project backend/IntegrationGateway.Api/IntegrationGateway.Api.csproj --urls http://127.0.0.1:5080
```

**MOCK mode rules:** HTTPS remote endpoints are supported. HTTP is allowed only for loopback addresses. Dynamics can call the Gateway for the mock workflow. Gateway forwarding to a Dynamics custom service is available in LIVE mode with Entra JWT and PostgreSQL.

Optional: use the PostgreSQL store with `Gateway__Persistence="Postgres"` and `ConnectionStrings__GatewayDatabase`. MOCK mode does **not** seed shipments inside Gateway storage; records arrive from HTTP lookups.

## 4. PowerShell window C — Next.js Gateway portal

```powershell
$env:DOTNET_BACKEND_URL="http://127.0.0.1:5080"
npm install
npm run dev
```

Open **http://localhost:3000**, enter the sample ACI and select **استعلام ACI**. The request path is:

`Next.js (/api/v1/shipments/ACI) → Gateway :5080 → Mock API :5090 → Gateway mapping/cache → Next.js response`.

The ACI length in the simulator is **19 characters**. Available fictional IDs:
- `4158478851991234001` — household items, starts `NOT_READY`
- `2300641321991235002` — eyewear, starts `UNDER_REVIEW`
- `4406798181991236003` — packaged pasta, starts `READY_FOR_DEDUCTION`

The mock admin portal edits the **source data**. In Gateway MOCK mode the old Excel import/status editing actions are disabled: use the mock portal, then repeat the ACI lookup in Gateway to refresh its local cache. A `GET /api/v1/shipments` returns cached data only, not the entire mock source.

## 5. API contract and verification

| System | Method | Route | Purpose |
|---|---|---|---|
| Mock :5090 | GET | `/api/v1/health` | Liveness, no key |
| Mock :5090 | GET | `/api/v1/shipments` | All independent mock records |
| Mock :5090 | GET | `/api/v1/shipments/{aci}` | Return raw canonical MockShipment JSON |
| Mock :5090 | GET | `/api/v1/declarations/{id}` | Return a customs declaration and items |
| Mock :5090 | POST | `/api/v1/admin/status` | Change third-party source status |
| Mock :5090 | POST | `/api/v1/admin/import` | Import 1–100 test JSON shipment records |
| Mock :5090 | POST | `/api/v1/admin/reset` | Reset to fictional seed records |
| Gateway :5080 | GET | `/api/v1/health` | Shows `thirdPartyMockMode:true` |
| Gateway :5080 | GET | `/api/v1/shipments/{aci}` | **Real HTTP lookup** from mock service in MOCK mode |
| Gateway :5080 | GET | `/api/v1/shipments` | Locally cached records only |
| Gateway :5080 | GET | `/api/v1/integration/logs` | Gateway audit; Gateway API key required |
| Gateway :5080 | POST | `/api/v1/integration/d365/preview` | Proposed D365 X++ JSON request, **does not forward** |

All mock API endpoints except `health` require `X-Mock-Api-Key`. Gateway mock-mode audit and mapping preview require `X-Gateway-Api-Key`. Both keys are server-side secrets; never use `NEXT_PUBLIC_*` or commit them.

### Test sample

```powershell
# 1. Direct source lookup:
$headers = @{ "X-Mock-Api-Key" = $env:Mock__ApiKey }
Invoke-RestMethod -Headers $headers http://127.0.0.1:5090/api/v1/shipments/4158478851991234001

# 2. Indirect Gateway lookup (fetches source via HTTP):
Invoke-RestMethod http://127.0.0.1:5080/api/v1/shipments/4158478851991234001

# 3. Modify source:
Invoke-RestMethod -Method Post -Headers $headers -ContentType "application/json" `
  -Body '{"acid":"4158478851991234001","status":"READY_FOR_DEDUCTION"}' `
  http://127.0.0.1:5090/api/v1/admin/status

# 4. Requery Gateway; updated status is read from the independent source:
Invoke-RestMethod http://127.0.0.1:5080/api/v1/shipments/4158478851991234001

# 5. Preview proposed D365 payload, never actual posting:
$gwHeaders = @{ "X-Gateway-Api-Key" = $env:Gateway__ApiKey }
Invoke-RestMethod -Method Post -Headers $gwHeaders -ContentType "application/json" `
  -Body '{"acid":"4158478851991234001","legalEntity":"EG01","operation":"DECLARATION_READY"}' `
  http://127.0.0.1:5080/api/v1/integration/d365/preview
```

## 6. Expected errors
- Unrecognized ACI (but 19 digits): source returns 404, Gateway converts to `ACID_NOT_FOUND` HTTP 404.
- Wrong mock API key: external service returns HTTP 401, Gateway reports upstream failure HTTP 502.
- Mock unavailable: Gateway responds HTTP 502 `EXTERNAL_SOURCE_UNAVAILABLE`.
- Mock response invalid vs canonical Shipment contract: Gateway responds HTTP 502 `NAFEZA_PAYLOAD_MAPPING_REQUIRED`.
- Invalid ACI length: HTTP 400.
- Update status to READY without declaration and items: HTTP 422.
- Gateway D365 mapping preview without key: 401; preview never creates a Dynamics transaction.
- Gateway receives data but does **not** execute quota deductions. D365 is still unconnected.

## 7. Deliverable boundaries and next phase

- **Delivered mock architecture:** a separate executable, separate API and mutable data store; Gateway external HTTP connector, controlled MOCK runtime mode and JSON preview for future X++.
- **Not yet delivered:** official NAFEZA API contract, authorized D365 X++ service, actual importer/quota matching, OAuth/Entra end-to-end tests against D365, delivery queue/idempotency and production release.
- The two systems live in the same repository for ease of local handover but run separately. `third-party/MockNafeza.Api` can later be extracted into a separate Git repository if the team needs independent ownership/deployment.
- To migrate to an official source, **do not** simply rename this mock or promote mock credentials. Implement verified DTO mapping and security based on NAFEZA's contract, and validate through UAT.

**CI:** `.github/workflows/mock-integration.yml` launches both .NET services and verifies a real HTTP lookup, source status change, Gateway cache refresh, 404 behavior, and D365 preview without posting.

## Importer tax registration
The shipment list/detail shows TRN beside importer name and CR. In the mock portal select a shipment, enter its nine-digit test TRN and click **حفظ الرقم الضريبي للشحنة**; re-query Gateway. Authenticated endpoint: POST /api/v1/admin/tax-registration with JSON acid and taxRegistrationNumber (string). Existing original synthetic seeds are backfilled only on exact ACI/name/CR match when blank; other legacy rows are not invented. Published certificate snapshots are unchanged; corrections require a new revision. Excel exports the same canonical field in Shipments; Gateway import remains SIMULATION-only.

The additional UAT fixtures (ACI 9900000002026120504, 9900000002026120505, 9900000002026120506) are inserted if missing when an existing mock store starts after the update. No existing rows are overwritten and workflow files are not reset. Fresh mock stores and an explicit reset contain six fixture shipments.
