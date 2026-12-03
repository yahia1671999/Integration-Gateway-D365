# Technical Handover — Integration-Gateway-D365
**Release:** ASP.NET Core 10 API transition (feature branch) • 2026-11-30

## 1. Delivery contents
- `app/page.tsx` — Arabic RTL React frontend, Excel parsing (XLSX -> JSON), shipment lookup, declaration status and audit viewing.
- `next.config.ts` — forwards `/api/v1/*` to the separately running .NET API configured by `DOTNET_BACKEND_URL`.
- `backend/IntegrationGateway.Api/Program.cs` — actual .NET API endpoints and auth policies.
- `backend/IntegrationGateway.Api/Domain.cs` — field mapping and 19-digit ACI validation.
- `backend/IntegrationGateway.Api/Storage.cs` — Memory simulator / PostgreSQL stores.
- `backend/IntegrationGateway.Api/Connectors.cs` — guarded NAFEZA and D365 external adapters, OFF by default.
- `backend/IntegrationGateway.Api/Seed/demo-shipments.json` — three invented records only.
- `docs/API_ENDPOINTS.md` / `docs/openapi.yaml` — API contracts.
- **`docs/DOTNET_BACKEND.md` — full operational developer, deployment, security, integration, and UAT instructions.**

## 2. Process ownership and contract
NAFEZA: customs shipment and declaration authority; D365: importer registration, quota balances, approval workflow and actual deduction posting; Gateway: secure movement, validation, audit and forwarding only. The Gateway must NOT deduct quotas.

Stage 1: ACI (19 digits in the supplied workbook) -> NAFEZA adapter -> importer match/registration on D365 -> manifest, bill, ports, dates, containers and invoices. Stage 2: declaration READY_FOR_DEDUCTION -> customs item lines -> D365 validation and posting (not Gateway).

## 3. What works, what remains
Works in SIMULATION: three seeded shipments, .NET GET API, UI integration with backend, JSON import from browser-parsed Excel, status updates, server audit, optional shared PostgreSQL. CI compiles .NET/Next and runs smoke tests (check the GitHub Actions results before release).

Not yet delivered: official NAFEZA API DTO mapping, NAFEZA webhook/polling, D365 X++ JSON custom service contract, tenant-specific Entra application permissions, D365 importer matching, production approval workflow, delivery retries/outbox, and a signed end-to-end test. These integrations are intentionally disabled by default.

## 4. Platform and hosting
Frontend Next.js can be hosted on Vercel; backend must be deployed separately on a .NET-capable host (IIS/Azure App Service/container). Vercel's DOTNET_BACKEND_URL must be an HTTPS host that the Vercel server can reach. `localhost:5080` works only for local development.

## 5. Security gates
SIMULATION writes and logs require `X-Gateway-Api-Key`; real/live requires Entra JWT and PostgreSQL. Keep all secrets out of Git and browser storage. Do not upload actual customs Excel to a public demo. Use HTTPS and a restricted network for team testing.

**Full implementation and launch checklist:** [DOTNET_BACKEND.md](./DOTNET_BACKEND.md).

### Importer identity extension
Transfer importer name, CR and TRN together. TRN source is the canonical `taxRegistrationNumber` string; Excel Shipments, Gateway responses, certificate snapshot and proposed D365 JSON preserve it. X++ test service validates the format; real Dynamics party registration/EDT mapping and matching require sign-off. Empty legacy values are visible as missing, not inferred.
