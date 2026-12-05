# NAFEZA ↔ Dynamics 365 F&O Integration Gateway

> **Architecture:** Next.js/React user interface + **ASP.NET Core 9 (.NET) API** + optional PostgreSQL.\
> **Mode:** SIMULATION by default. **No live NAFEZA or Dynamics connection is currently configured.**
>
> The independent source repository is `yahia1671999/Integration-Gateway-D365`. This is NOT the Free-Zone-Import-Declaration application.

## Architecture

```text
Browser (Next.js, port 3000)
    │ /api/v1/* (server-side Next.js reverse rewrite)
    ▼
ASP.NET Core Web API (port 5080)
    ├── Shipments / Declarations / Import / Status / Audit
    ├── Local memory demo OR PostgreSQL persistence
    ├── NAFEZA outbound adapter (OFF until official contract)
    └── D365 F&O outbound adapter (OFF until X++ custom service & Entra configuration)
```

- `app/page.tsx`: UI; calls `/api/v1/*` to read/change data.
- `next.config.ts`: reverse proxy configured with `DOTNET_BACKEND_URL`.
- `backend/IntegrationGateway.sln`: Visual Studio solution for the .NET 9 API.
- `backend/IntegrationGateway.Api/`: .NET 9 backend/API.
- `backend/IntegrationGateway.Api/Storage.cs`: Memory and PostgreSQL providers.
- `backend/IntegrationGateway.Api/Connectors.cs`: guarded, configurable external adapters.
- `backend/IntegrationGateway.Api/Seed/demo-shipments.json`: six fictional ACI records with **19 digits stored as strings**.
- `docs/DOTNET_BACKEND.md`: detailed handover and deployment.
- `docs/API_ENDPOINTS.md` and `docs/openapi.yaml`: API contracts.

## Local setup (Windows PowerShell, two terminals)

Requirements: **.NET 9 SDK**, Node.js 22 LTS, Git.

```powershell
git clone https://github.com/yahia1671999/Integration-Gateway-D365.git
cd Integration-Gateway-D365

# Terminal 1: .NET backend
$env:Gateway__Mode="SIMULATION"
$env:Gateway__Persistence="Memory"
$env:Gateway__ApiKey="CHANGE-THIS-TO-A-SECURE-LOCAL-KEY-OF-32-CHARS"
dotnet run --project backend/IntegrationGateway.Api/IntegrationGateway.Api.csproj --urls http://127.0.0.1:5080

# Terminal 2: Next.js frontend (run from repo root)
$env:DOTNET_BACKEND_URL="http://127.0.0.1:5080"
npm install
npm run dev
```

Open http://localhost:3000. In **إعدادات الربط**, enter the test API key from Terminal 1 for import and status writes. The local portal remembers the key after you click **حفظ المفتاح واختبار الاتصال**. Use **مسح المفتاح المحفوظ** to remove it from the browser. GET routes in SIMULATION are available without a key, except the audit log.

Test:

```powershell
Invoke-RestMethod http://127.0.0.1:5080/api/v1/health
Invoke-RestMethod http://127.0.0.1:5080/api/v1/shipments
Invoke-RestMethod http://127.0.0.1:5080/api/v1/shipments/4158478851991234001
```

The demo data is in memory by default and resets on API restart. To share data across team machines, configure PostgreSQL per `docs/DOTNET_BACKEND.md`.

## Endpoints

| Method | Path | Function |
|---|---|---|
| GET | `/api/v1/health` | Backend status (not live connectivity proof) |
| GET | `/api/v1/shipments` | List |
| GET | `/api/v1/shipments/{acid}` | 19-digit lookup; in LIVE asks NAFEZA |
| GET | `/api/v1/declarations/{id}` | Declaration and lines |
| POST | `/api/v1/simulator/import` | JSON batch import parsed by browser XLSX |
| POST | `/api/v1/simulator/status` | Change simulated customs status |
| GET | `/api/v1/integration/logs` | Audit entries |
| POST | `/api/v1/integration/d365/sync` | Guarded LIVE forwarding; **not** deduction posting |

Write endpoints require `X-Gateway-Api-Key` in simulation. LIVE requires Microsoft Entra JWT, PostgreSQL, and enabled/configured adapters. OpenAPI is available in Development at `http://127.0.0.1:5080/openapi/v1.json`.

## Deployment

- **Frontend:** Vercel Next.js, with `DOTNET_BACKEND_URL` set to a **reachable HTTPS API host**.
- **Backend:** deploy the .NET container or `dotnet publish` output to a separate IIS/Azure App Service/Docker host. Vercel cannot reach the developer's `localhost`.
- **Database:** PostgreSQL in a protected network; never send real importer/customs records to the public demo.

A build pipeline in `.github/workflows/build.yml` builds both applications and smoke-tests the .NET API.

## Integration boundaries / next steps

The NAFEZA official REST routes, authentication headers, payload schema and event readiness contract are not supplied. The D365 X++ custom service endpoint and mapping, Entra app registration and legal entity mapping are also pending. Connectors are intentionally disabled until those contracts are approved. **A successful demo is not proof of live integration or deduction.** Dynamics remains the system that validates and posts quota deductions.

## Data contract / field dictionary

- [Data Dictionary (all C# fields, data types, validation, JSON responses and proposed NAFEZA ↔ D365 mapping)](docs/DATA_DICTIONARY.md)
- **Source of truth:** `backend/IntegrationGateway.Api/Domain.cs`; external mappings are unapproved until NAFEZA and D365 teams confirm them.

## Separate NAFEZA Third-Party Mock (Integration Test)

A **separate .NET 9 application** and administration portal are included under
`third-party/MockNafeza.Api`. It runs on **port 5090**, has its own test data store,
and is queried by Gateway through HTTP in `Gateway__Mode=MOCK`.
The Gateway does not preload the mock shipments in MOCK mode. This proves the
source is independent, and allows testing source updates, 401/404 and mapping.

**[Complete 3-terminal setup and end-to-end UAT → docs/THIRD_PARTY_MOCK.md](docs/THIRD_PARTY_MOCK.md)**

The independent mock is **not** official NAFEZA, and the
`/api/v1/integration/d365/preview` endpoint never posts into Dynamics.
Do not deploy mock data or demo API keys to production.

## Bidirectional customs workflow — MOCK only

Read [Integration Technical Specification](docs/INTEGRATION_TECHNICAL_SPECIFICATION.md) for five integration points, DTOs, validation, error codes and UAT. The Gateway portal now has **التكامل في الاتجاهين** and the independent Mock portal can publish versioned customs certificates. Run Gateway in MOCK mode; install .NET 9 and .NET 10 SDKs. The mock stores acknowledgments and reported approvals, never actual D365 quota postings.

### Importer tax registration number (TRN)
The mock source and Gateway display the TRN next to importer name and CR. Use the mock admin screen to save a nine-digit test TRN as text, then refresh the ACI lookup. The Excel Shipments sheet and D365 mapping preview include `taxRegistrationNumber`. Original fictional seed identities receive missing-value backfill without resetting workflow data. Existing certificate snapshots are immutable; actual official source/target mapping remains pending.

Three additional synthetic UAT shipments (9900000002026120504–9900000002026120506) are seeded non-destructively in existing mock stores at startup. Refresh the Gateway shipment list or query each ACI individually. No reset is necessary.
