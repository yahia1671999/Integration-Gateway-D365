# .NET Backend — Technical Handover (NAFEZA ↔ D365 F&O)
Version 2.0 • 2026-11-30 • Team handover / simulation-first

## 1. What is implemented
A standalone **ASP.NET Core 9 Web API** alongside Next.js frontend. The front end proxies /api/v1/* to the .NET service using DOTNET_BACKEND_URL. There is no Next.js business API anymore. The source includes:
- `Program.cs`: HTTP endpoints, Entra JWT in LIVE, simulation API-key gate, input validation, CORS and correlation IDs.
- `Domain.cs`: DTOs, 19-digit ACI regex, readiness rules and canonical JSON response.
- `Storage.cs`: process-memory simulation store; optional PostgreSQL JSONB shipment records + audit log.
- `Connectors.cs`: NAFEZA lookup adapter and D365 OAuth client-credentials adapter (disabled until official contracts).
- `Seed/demo-shipments.json`: 6 synthetic 19-digit ACIs. Synthetic identities never represent valid government records.
- `backend/Dockerfile`: container build; `.github/workflows/build.yml`: .NET + Next build and smoke test.

**Important**: .NET does not execute a quota deduction. It only forwards information to D365 for its own business validation/posting.

## 2. Technical architecture
```text
Browser → Next.js on :3000 → same-origin /api/v1 (rewrite)
                              → ASP.NET Core on :5080
                               ├── validation / correlation ID / audit
                               ├── Memory (demo) OR PostgreSQL (shared)
                               ├── NAFEZA API Adapter (LIVE, currently disabled)
                               └── D365 JSON Service Adapter (LIVE, currently disabled)
```
At startup, LIVE enforces PostgreSQL + Entra JWT + connectors Enabled. However, Enabled alone is NOT enough: official payload mappings and integration-specific acceptance tests are mandatory before enabling real traffic.

## 3. Developer setup (Windows)
Install .NET 9 SDK and Node.js 22. In the repository root, open two PowerShell terminals.

Backend:
```powershell
$env:Gateway__Mode="SIMULATION"
$env:Gateway__Persistence="Memory"
$env:Gateway__ApiKey="YOUR_RANDOM_32_PLUS_CHARACTER_DEMO_SECRET"
dotnet run --project backend/IntegrationGateway.Api/IntegrationGateway.Api.csproj --urls http://127.0.0.1:5080
```

Frontend:
```powershell
$env:DOTNET_BACKEND_URL="http://127.0.0.1:5080"
npm install
npm run dev
```

Then open http://localhost:3000, navigate to `إعدادات الربط`, and enter the SIMULATION API key for write operations. Never store the key in a repo or in `NEXT_PUBLIC_*` variables.

OpenAPI in ASPNETCORE_ENVIRONMENT=Development: `http://127.0.0.1:5080/openapi/v1.json`. Swagger UI is not installed; use Swagger Editor to view the JSON.

## 4. Shared PostgreSQL option (recommended for multi-user internal staging)
Set:
```powershell
$env:Gateway__Persistence="Postgres"
$env:ConnectionStrings__GatewayDatabase="Host=DB_HOST;Database=gateway;Username=...;Password=...;SSL Mode=Require"
```
On startup, the API creates `gateway_shipments` (ACID 19-character primary key, JSONB payload, updated timestamp) and `gateway_audit` (correlation, outcome, timestamp). Initial fake fixtures are inserted only in SIMULATION mode using ON CONFLICT DO NOTHING. LIVE mode never seeds demo rows.

Memory store is process-local and resets on restart. It is for training only. For controlled operational staging use PostgreSQL with TLS, backups, least-privilege credentials and audited migrations. The schema initializer in this version must be replaced with formal DB migrations before production.

## 5. API contract

| Method | Path | Role |
|---|---|---|
| GET | /api/v1/health | Liveness/config flags; never proves real connection |
| GET | /api/v1/shipments | Stored shipment list |
| GET | /api/v1/shipments/{acid} | SIMULATION: store; LIVE: NAFEZA then upsert |
| GET | /api/v1/declarations/{id} | Find by declaration number |
| POST | /api/v1/simulator/import | Upsert JSON batch 1–100, validation and duplicate detection |
| POST | /api/v1/simulator/status | Set NOT_READY / UNDER_REVIEW / READY_FOR_DEDUCTION / SHIPMENT_RECEIVED |
| GET | /api/v1/integration/logs | Recent server audit entries |
| POST | /api/v1/integration/d365/sync | Only LIVE; forwards shipment/declaration-ready candidate |

Simulation writes + logs use request header `X-Gateway-Api-Key`, sourced from `Gateway__ApiKey`. Missing/short API key configuration returns HTTP 503; invalid key returns 401. LIVE routes require a valid Microsoft Entra JWT for Auth:Authority and Auth:Audience.

The browser parses uploaded Excel on the client (five sheets: Shipments, Containers, Invoices, Declarations, DeclarationItems) and POSTs normalized JSON. There is no server multipart XLSX endpoint. The 19-digit ACI must be stored as **text** in Excel; numeric cells may already have lost trailing precision.

Statuses can make a declaration **eligible** for deduction only. `DEDUCTED` is deliberately not accepted by the simulation API. Dynamics remains responsible for quotas, approvals, posting and reversals.

## 6. NAFEZA adapter contract / tasks
`Nafeza:Enabled` default FALSE, `BaseUrl` must be HTTPS, `LookupPathTemplate` must include `{aci}`. Auth token and header are configurable but MUST be confirmed with NAFEZA's official integration team. Incoming JSON currently expects canonical `Shipment` properties; alternative official schemas require an explicit mapper and tests. Unrecognized payloads fail as `NAFEZA_PAYLOAD_MAPPING_REQUIRED`; they are not silently accepted.

Required official details: contract/Swagger or WSDL, identifier semantics, environment endpoints (test/prod), authentication, shipment DTOs, status change events vs polling, declaration line data, response pagination/limits, rate limits, retries and cancellation states.

## 7. Dynamics 365 F&O adapter / tasks
Use Microsoft Entra ID client credentials (server-to-server) and a dedicated registered app. Under F&O: System Administration → Setup → Microsoft Entra applications, bind the app to a suitable least-privilege service account. Confirm legal entity permissions.

Configuration:
```text
D365__Enabled=true
D365__BaseUrl=https://YOUR-ENVIRONMENT
D365__TenantId=YOUR-TENANT-ID
D365__ClientId=YOUR-APP-ID
D365__ClientSecret=<secret in secure environment>
D365__CustomServicePath=/api/services/YOUR_GROUP/YOUR_SERVICE/YOUR_OPERATION
```
The .NET connector obtains an OAuth 2.0 token with `{D365 origin}/.default`, then POSTs `{ request: {acid, legalEntity, operation, shipment, correlationId} }`. This request shape is **proposed**, NOT an approved X++ service contract. Align it with the actual D365 operation parameter name, legal entity, validation and response schema before enabling D365. Accepting HTTP 200 alone is not proof of a financial deduction. The .NET sync result explicitly returns `deductionPerformed=false`.

## 8. Security / operational readiness
- Keep NAFEZA and D365 credentials server-side. Keep credentials out of source control and frontend public environment variables. The loopback portal can remember the Gateway test key in localStorage.
- LIVE requires JWT and HTTPS at the edge; configure network policies, secret vault, service accounts, logging controls, certificate validation and authorized callers.
- Do not host .NET inside the Next.js Vercel static build. Run .NET on IIS, Azure App Service, container host or another supported HTTP service and point Vercel's server-side `DOTNET_BACKEND_URL` to its **publicly reachable HTTPS URL**.
- Protect logs: correlation ID + error category only; no raw tokens or importer payloads. Configure retention and archival externally.
- Add before production: idempotency keys, outbox/queue/retry and dead-letter support, quota-state reconciliation, DB migrations, load testing, automated contract tests, secure reverse proxy and optional human approval workflow.
- Public GitHub contains ONLY synthetic test records. Never commit genuine source Excel or credentials.

## 9. End-to-end UAT
1. Health returns 200 with SIMULATION; external connector flags false.
2. List contains exactly three seeded synthetic ACI identifiers (unless a staging database has been modified).
3. GET 4158478851991234001 returns shipment; GET 124 returns 400; unknown valid 19-digit ACI returns 404.
4. Browser Excel import -> POST /simulator/import -> GET list shows the imported records for all clients sharing same backend store.
5. POST status READY_FOR_DEDUCTION checks declaration number and item lines, updates audit and readiness flag; never executes D365 posting.
6. Missing API key -> 401 when a secure key is configured; an unconfigured server returns 503.
7. Turn on LIVE only after Entra credentials, official NAFEZA contract, D365 X++ service and independent UAT sign-off are available.
8. Verify no production file uploads, no secret exposure and audit timestamp/correlation consistency.

## 10. Known limitations / go-live
**Ready for controlled simulator and integration-contract implementation; NOT production-connected.** Entra config, physical PostgreSQL, approved service schemas and UAT remain outstanding. The NAFEZA adapter presently assumes a canonical JSON response; real schema mapping is a mandatory implementation step. No job polling, webhook verification or reliable delivery queue is implemented. The initial Postgres schema is lightweight; formal database migrations and operational hardening are still required.

## References
- Microsoft F&O endpoints: https://learn.microsoft.com/dynamics365/fin-ops-core/dev-itpro/data-entities/services-home-page
- Microsoft F&O custom services: https://learn.microsoft.com/dynamics365/fin-ops-core/dev-itpro/data-entities/custom-services
- Microsoft .NET support policy: https://dotnet.microsoft.com/en-us/platform/support/policy

## Importer TRN
Canonical Shipment.TaxRegistrationNumber is serialized as taxRegistrationNumber in JSONB, raw lookup, declaration and D365 mapping. No SQL column migration is necessary. Excel Shipments.taxRegistrationNumber is text; validate 9 ASCII digits when present, allow blank legacy records, never generate a real TRN from other identifiers. D365 mock service validates its string format; actual party registration mapping awaits approval.
