# API Endpoints — ASP.NET Core 9 Gateway
Version 2.0 | 2026-11-30 | API base: `http://127.0.0.1:5080/api/v1` (local)

**The API is provided by .NET, not Next.js.** Next.js proxies same-origin `/api/v1/*` to the .NET service via `DOTNET_BACKEND_URL`. The adapters are OFF until official NAFEZA/D365 contracts are provided.

| Method | Endpoint | Scope | Response |
|---|---|---|---|
| GET | /health | Public liveness/config flags | 200 |
| GET | /shipments | SIMULATION, secured JWT in LIVE | 200 |
| GET | /shipments/{acid} | 19-digit ACID; LIVE calls NAFEZA | 200 / 400 / 404 / 502 |
| GET | /declarations/{id} | Stored declaration and lines | 200 / 404 |
| POST | /simulator/import | SIMULATION + API key | 200 / 400 / 401 / 403 / 409 / 422 / 503 |
| POST | /simulator/status | SIMULATION + API key | 200 / 400 / 401 / 403 / 404 / 422 / 503 |
| GET | /integration/logs?take=100 | API key in SIMULATION; Entra JWT in LIVE | 200 / 401 / 503 |
| POST | /integration/d365/sync | LIVE + Entra JWT, configured D365 custom service | 200 / 400 / 404 / 409 / 502 / 503 |

Health example:
```json
{"status":"ok","backend":"ASP.NET Core 9","mode":"SIMULATION","persistence":"Memory","nafezaConnected":false,"d365Connected":false,"nafezaConfigured":false,"d365Configured":false,"persistentServerStorage":false}
```
The health response does NOT indicate a successful live ping.

GET shipment example: `GET /api/v1/shipments/4158478851991234001`; response is a canonical flattened shipment with `acid`, `importerName`, `commercialRegister`, `taxRegistrationNumber`, `manifestNumber`, `billNumber`, `loadingCountry`, `loadingPort`, `dischargePort`, `shippingDate`, `dischargeDate`, `containers`, `invoices`, `declarationStatus`, `items` and `deductionEnabled`. Values are fictional and sourced from `backend/IntegrationGateway.Api/Seed/demo-shipments.json`.

19-digit validation:
- `GET /shipments/124` => HTTP 400 `INVALID_ACID_FORMAT`.
- `GET /shipments/1234567890123456789` => HTTP 404 `ACID_NOT_FOUND` in demo if absent.
- ACI is a TEXT string end-to-end. Never convert to a floating-point number or Excel numeric cell.

POST import:
```http
POST /api/v1/simulator/import
Content-Type: application/json
X-Gateway-Api-Key: <local-demo-secret>

{"shipments":[{"acid":"4158478851991234001","importerName":"...", "commercialRegister":"...", "taxRegistrationNumber":"010000001", "billNumber":"...", "status":"NOT_READY", "containers":[], "items":[]}]}
```
Other optional fields are part of the DTO in `Domain.cs`. `1..100` records accepted; duplicate ACI inside the request returns 409; repeated existing ACI is **updated**, not rejected. Invalid records produce 422. The UI parses five-sheet XLSX and POSTs JSON; the API does not accept multipart XLSX.

POST status:
```http
POST /api/v1/simulator/status
Content-Type: application/json
X-Gateway-Api-Key: <local-demo-secret>

{"acid":"4158478851991234001","status":"READY_FOR_DEDUCTION"}
```
Allowed: `SHIPMENT_RECEIVED`, `NOT_READY`, `UNDER_REVIEW`, `READY_FOR_DEDUCTION`. Ready requires a declaration number and at least one item. **DEDUCTED is not accepted.** No deduction is posted in D365.

GET logs: `GET /api/v1/integration/logs?take=50`, header `X-Gateway-Api-Key` in simulation.

POST D365 sync:
```json
{"acid":"4158478851991234001","legalEntity":"USMF","operation":"SHIPMENT"}
```
or operation `DECLARATION_READY` only when ready. LIVE only, uses Entra auth outbound, requires configured D365 JSON custom service. Response `deductionPerformed:false` even when forwarding was acknowledged. X++ input contract is not finalized.

Authentication:
- SIMULATION: public GETs for fictional data; mutations/logs require `X-Gateway-Api-Key` (minimum 20 characters). Key omitted in config => 503 `API_KEY_NOT_CONFIGURED`.
- LIVE: `Auth__Mode=Entra`, `Auth__Authority`, `Auth__Audience`; all API endpoints other than health enforce bearer JWT. LIVE requires PostgreSQL and both connector Enabled flags, and real DTO mapping still must be approved.

Source of truth: .NET implementation under `backend/IntegrationGateway.Api/Program.cs`. For full environment setup and risks see `docs/DOTNET_BACKEND.md`. Development-only runtime OpenAPI: `/openapi/v1.json`.

### Importer tax registration (TRN)
Shipment, declaration and certificate snapshot responses include the importer TRN as `taxRegistrationNumber`; D365 preview maps it to `request.shipment.taxRegistrationNumber`. The X++ test service receives it inside the JSON string parameter `_shipmentJson`. Mock-only source edit: `POST http://127.0.0.1:5090/api/v1/admin/tax-registration` with `X-Mock-Api-Key` and body `{"acid":"4158478851991234001","taxRegistrationNumber":"010000001"}`. 200 saved, 401 unauthorized, 400 malformed ACI, 404 missing ACI, 422 invalid TRN. Re-query Gateway afterward. Published certificate snapshots remain immutable. All numbers shown are synthetic; empty is allowed for legacy data.

### Completed deduction status
After accepted POST `/workflow/deduction-approval` in MOCK, list and individual source shipment reads expose `status: DEDUCTED`; Gateway ACI lookup returns `declarationStatus: DEDUCTED`, `deductionEnabled: false`, `deductionCompleted: true`. Existing persisted approvals are projected on read, without changing historical certificate snapshots. Manual status and import cannot fabricate completion, and completed shipments cannot be reopened by source status edits. Repeat identical message ID returns the original receipt; a second approval is rejected. No actual financial posting is performed by the mock.

### Customs release control (MOCK only)
| Method and route | Owner | Required fields (in addition to UUID messageId and string acid) |
|---|---|---|
| POST :5090/api/v1/admin/workflow/release-hold | NAFEZA mock | holdReference, holdReason, heldAt |
| POST :5080/api/v1/workflow/free-zone-completion | D365 via Gateway | holdReference, decisionReference, decision, completedAt |
| POST :5090/api/v1/admin/workflow/release-resume | NAFEZA mock | holdReference, customsResumeReference, resumedAt |
All POSTs are key-protected and return receipts. Invalid transitions/references return 409; invalid business fields 422. The completion endpoint rejects fields outside the allowlist. Same messageId and payload retry returns the original receipt. D365 must confirm internal procedures and settlement before sending its final decision; Gateway and NAFEZA do not receive or verify treasury amounts, references or payment records for this flow. The older free-zone-decision and free-zone-payment routes are removed. Decision text must not embed payment details. Customs must explicitly resume before deduction is eligible; one hold per ACI. Legacy local mock cases preserve prior completed outcomes without projecting financial fields.


## Amendment — customs declaration and deduction metadata (2026-12-21)

- `preliminaryNumber` (string, nullable on legacy data): source preliminary customs certificate number; publication populates the shipment and certificate snapshot.
- `customsAcceptedValue` (decimal, read-only, EGP): exact sum of all `items[].finalValue`; no FX conversion or rationing in Gateway. The reported value in a Dynamics deduction request remains a separate existing contract field.
- `deductionApprovalMessageId` (UUID, nullable): accepted Dynamics messageId, NOT the mock receiptId. `deductionApprovedAt` (DateTimeOffset, nullable): source approvedAt including time and offset, not receivedAt. The confirmation route accepts approvedAt optionally for backward compatibility; older records without it show no date. Metadata is projected from accepted workflow state; imports cannot create approvals. Reversal clears the projected confirmation. Published certificate snapshots are not overwritten by deduction metadata.
- `declarationYear` (integer, four digits) and `declarationPart2` through `declarationPart6` (strings): six cells ordered right to left, no invented business meanings. All six or none, preserving leading zeros and letters. Existing declarationNumber is retained as a stable legacy lookup key; only when blank it is composed from the six values separated by / (internal fallback, not an official customs format). Older records are not heuristically split.
- Source editor: POST /api/v1/admin/declaration-parts on Mock NAFEZA with acid and the six fields; blocked while held or after deduction. Lookup, list, declaration response, certificate snapshot, preview and Excel Declarations export expose new fields; Excel imports source components and preliminary number only, not approval metadata or the computed sum. No real NAFEZA mapping or live posting changes.

## Multiple bills of lading per ACI — additive change (2026-12-28)

- Canonical `bills[]` array of objects: `number` (required unique nonblank, case-insensitive after trim), optional `manifestNumber`, `deliveryOrder`, `loadingCountry`, `loadingPort`, `dischargePort`, `shippingDate`, `dischargeDate`. Source details are not invented.
- Legacy `billNumber` remains the first bill number. Omitted bills fall back to the single existing bill and shipment-level metadata; an explicit empty array is rejected. Existing shipment-level manifest/port/date fields remain unchanged (not overwritten by per-bill metadata).
- `billCount` is computed. `invoices[].billNumber` and `containers[].billNumber` are optional source-provided references to a bill of the same ACI. Missing references remain unassigned; this contract does not assume an invoice must belong exclusively to one bill in all source systems. Duplicate invoices and containers are still rejected at shipment level.
- Existing shipment lookup and import endpoints carry the new fields; Dynamics preview and declaration/certificate responses retain the arrays. Excel adds Bills sheet and optional billNumber columns in Invoices/Containers. No changes to rationing, customs value, or deduction workflow. Official NAFEZA mapping must be confirmed.
