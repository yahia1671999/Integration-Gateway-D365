# Backend & Integration Technical Handover — NAFEZA Gateway
**Document:** NAF-TECH-HO-001 | **Version:** 1.0 | **2026-11-19**  
**Recipient:** Backend, D365 X++, Integration, QA, Security, DevOps.  
**Change scope:** Documentation-only. Existing application source has not been modified.

## 1. Purpose and business ownership
This middleware is designed to retrieve shipment information from NAFEZA by ACID, validate importer/commercial registration against Dynamics 365 F&O, and later relay customs declaration readiness and item lines. NAFEZA owns customs source records; Dynamics owns quota balances, workflows, authorization and deduction posting. The Gateway must **not post deductions**.

## 2. Two-stage workflow
**Stage A — Shipment lookup:** User enters ACID in Dynamics -> Gateway -> NAFEZA adapter / Excel simulator -> validate source shipment and commercial register -> return manifest number, bill number, loading country/port, discharge port, shipping/discharge dates, containers, invoice number/value/currency -> D365 reviews and processes.

**Stage B — Ready for deduction:** NAFEZA declaration changes to ready -> Gateway receives signed event or polls (official interface unconfirmed) -> fetch area/complex, container count, declarant, item lines (description, HS tariff, invoice value, currency, FX rate, final value, country of origin) -> Dynamics validates quotas and posts deduction under its own workflow.

## 3. Current implementation vs future
**Verified GitHub preview** (`yahia1671999/Integration-Gateway-D365` (`main`)): Next.js/React/TypeScript, Arabic RTL, browser XLSX importer, browser localStorage status/logs, static GET health and shipment/124. No connected NAFEZA/D365, no database-backed shared audit, and no authenticated integration.

**Separate expanded local ZIP**: adds Zod shipment schema, Neon PostgreSQL optional JSONB storage, `GET /declarations/{id}`, `POST /simulator/import`, `POST /simulator/status`; GET sample fallback when DB not configured. These are **not verified as deployed in the GitHub branch**. See the included full local handover package for detailed schema/constraints.

## 4. Architecture
```text
NAFEZA (future official API) ---> NAFEZA Adapter --+
                                                    +--> Validation / Mapping / Idempotency / Audit --> D365 Connector --> Dynamics 365 F&O
Excel (browser simulator) ------> Simulator Adapter-+
```
The browser simulator currently does not talk to the static shipment API. Separate adapters from business logic before production.

## 5. Data model
Shipment: `acid`, `importerName`, `commercialRegister`, `manifestNumber`, `billNumber`, `loadingCountry`, `loadingPort`, `dischargePort`, `shippingDate`, `dischargeDate`, `invoiceNumber`, `invoiceValue`, `currency`, `containerCount`, `containers[]`, `declarationNumber`, `area`, `declarant`, `status`, `items[]`.
Container: `number`, `description`. Item: `lineNumber`, `description`, `hsCode`, `invoiceValue`, `currency`, `exchangeRate`, `finalValue`, `originCountry`.
Keep ACID and registration as strings; avoid floating-point monetary storage in production; use ISO currency codes and stable event/line IDs.

Status values in the separate local package: `SHIPMENT_RECEIVED`, `UNDER_REVIEW`, `NOT_READY`, `READY_FOR_DEDUCTION`, `DEDUCTED`. Local status API rejects `DEDUCTED` since deductions must happen within D365. Readiness flag is NOT an authorization to post.

## 6. Excel simulation
Five workbook sheets: `Shipments`, `Containers`, `Invoices`, `Declarations`, `DeclarationItems`. Link by ACID/declaration number. Browser storage is local to user/device; no server synchronization. The extra local-only POST import endpoint accepts **JSON**, not an XLSX multipart upload.

## 7. API and environment
Read `docs/API_ENDPOINTS.md` and `docs/openapi.yaml` for verified endpoint contract. Published API responds with top-level fields, while extended local API uses a nested `shipment`; harmonize via versioned contract before merge.
Local package variables: `DATABASE_URL` (Neon), `GATEWAY_API_KEY` (server POST requests), `D365_BASE_URL`, `NAFEZA_BASE_URL` (placeholders, not implemented connectors). No secrets in Git or `NEXT_PUBLIC_`.

## 8. Running and deploying
From the standalone repository root: `npm install && npm run dev`; `npm run build` before any merge. Vercel Root Directory must point to the application root. Preserve the existing default branch and production configuration. Do not promote untested preview code.

## 9. API security and persistence gaps
Preview GET endpoints public and hard-coded. Production needs Entra ID OAuth/roles, organization/legal entity isolation, secure signed source events, secrets rotation, input/file constraints, idempotent writes, transactions and schema migrations, immutable audit logs, reliable retry/outbox, dead-letter queue, monitoring, rate limits and data retention policy. Local-only storage uses `gateway_shipments(acid text PRIMARY KEY, payload jsonb, updated_at timestamptz)`; no transactional batch import and no production audit/outbox yet.

## 10. D365 integration design (not implemented)
Proposed custom X++ services: `GetImporterByRegistration`, `ImportShipmentData`, `ReceiveDeductionDeclaration`. Exact names, service endpoints, legalEntity, auth audience, access scopes and field mapping await D365 team approval. Gateway shall not perform quota balance calculations or financial postings.

## 11. UAT checklist
- GET `/api/v1/health` -> 200, external integrations false.
- GET `/api/v1/shipments/124` -> 200, `MAN-124`, `BL-124`, two containers, invoice `INV-124`, 25000 USD; `NOT_READY`, `deductionEnabled=false`.
- GET `/api/v1/shipments/999` -> 404 `ACID_NOT_FOUND`.
- Excel import and state changes work only inside browser for preview and must **not** be misrepresented as server sync.
- Extended backend after separate deployment: missing key 401; no DB 503; duplicate in same JSON batch 409; missing declaration items for ready 422; `DEDUCTED` 422.

## 12. Implementation backlog / owners
P0: Official NAFEZA API/auth/webhook-or-polling contract (Integration team); D365 X++ API/field mapping (D365 team); unified DTO/schema with contract tests (Backend); relational DB/migrations/audit/outbox (Backend/DBA); Entra/RBAC/tenant security (Security).
P1: Backend Excel import; adapter switch; retry/idempotency; integration logs; end-to-end D365 UAT.
P2: Reconciliation, performance and reliability/SLA tests.

## 13. Open decisions
Confirm NAFEZA API availability, actual status codes/semantics, 1:N bills/invoices/declarations, quantity-vs-value quota basis, FX source/date, cancellation/reversal paths, multi-legal-entity mapping, retention and approval workflows. No official answers have been established.

## 14. Go-live criteria
**Current state: NO-GO for production.** No official source or Dynamics connector, shared backend security, or signed end-to-end UAT exists. Do not process real sensitive customs data in this preview. Full Arabic handover and detailed local-only API diagnostics are included in the downloadable source package.
