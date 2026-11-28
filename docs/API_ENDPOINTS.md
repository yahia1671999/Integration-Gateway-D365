# API Endpoint Registry — NAFEZA Integration Gateway
Version 1.0 — 2026-11-19

## Scope and truth
This document reflects verified code on standalone GitHub repository `yahia1671999/Integration-Gateway-D365` on `main`. Only two GET API routes are implemented here. Browser Excel state is in localStorage, not server persistence. Real NAFEZA and Dynamics 365 connectors are NOT connected.

| Method | Path | Status | Description |
|---|---|---|---|
| GET | `/api/v1/health` | IMPLEMENTED DEMO | Health and integration flags |
| GET | `/api/v1/shipments/{acid}` | IMPLEMENTED DEMO | Synthetic shipment fixtures for the three 14-digit synthetic ACIDs, 125, and 126 |
| GET | `/api/v1/declarations/{id}` | LOCAL PACKAGE ONLY | Not in current GitHub branch |
| POST | `/api/v1/simulator/import` | LOCAL PACKAGE ONLY | JSON import with API key + database |
| POST | `/api/v1/simulator/status` | LOCAL PACKAGE ONLY | Simulated declaration status with API key + database |
| POST | `/api/v1/d365/sync` | NOT IMPLEMENTED | Planned contract |
| GET | `/api/v1/integration/logs` | NOT IMPLEMENTED | Planned durable audit API |
| POST | `/api/v1/nafeza/events` | NOT IMPLEMENTED | Proposed event receiver, pending official contract |

## GET /api/v1/health
HTTP 200:
```json
{"status":"ok","mode":"DEMO_SIMULATOR","nafezaConnected":false,"d365Connected":false,"persistentServerStorage":false}
```
An OK response does not verify NAFEZA, D365 or a database.

## GET /api/v1/shipments/{acid}
For `acid=26011240000001`, HTTP 200 (legacy example; actual fields, invoice amount and source values now follow `lib/demo-fixtures.ts`):
```json
{"success":true,"source":"DEMO_FIXTURE","acid":"26011240000001","importerName":"شركة الاختبار للاستيراد","commercialRegister":"CR-124","manifestNumber":"MAN-124","billNumber":"BL-124","loadingCountry":"CN","loadingPort":"Shanghai","dischargePort":"Port Said","shippingDate":"2026-11-10","dischargeDate":"2026-11-25","containers":[{"number":"CONT-124-A","description":"40FT"},{"number":"CONT-124-B","description":"20FT"}],"invoices":[{"number":"INV-124","value":25000,"currency":"USD"}],"declarationStatus":"NOT_READY","deductionEnabled":false}
```
For any ACID other than `26011240000001`, `125`, or `126`, HTTP 404:
```json
{"success":false,"error":"ACID_NOT_FOUND","acid":"999"}
```
The handler explicitly checks `acid === "26011240000001"`; uploads in the UI do NOT change this API response.

## Smoke tests
```bash
curl -i http://localhost:3000/api/v1/health
curl -i http://localhost:3000/api/v1/shipments/26011240000001
curl -i http://localhost:3000/api/v1/shipments/999
```
Expected: 200, 200, 404.

## Extended local-package API (NOT deployed on this GitHub branch)
The separate handover ZIP contains expanded source with:
- `GET /api/v1/declarations/{id}`: status, area, declarant, items and boolean readiness.
- `POST /api/v1/simulator/import`: JSON array of 1–500 validated shipments, `x-api-key` required and `DATABASE_URL` required. Success `{"success":true,"imported":1}`. Repeated stored ACID is UPDATED, not rejected.
- `POST /api/v1/simulator/status`: JSON `{"acid":"26011240000001","status":"READY_FOR_DEDUCTION"}`; validates declaration/items and rejects `DEDUCTED`.
- Errors: 401 UNAUTHORIZED; 503 DATABASE_NOT_CONFIGURED; 404 ACID_NOT_FOUND; 409 DUPLICATE_ACID within same batch; 422 DECLARATION_ITEMS_REQUIRED / DEDUCTION_MUST_BE_PERFORMED_IN_D365; 400 VALIDATION_FAILED / IMPORT_FAILED / STATUS_FAILED.
- Database: `gateway_shipments(acid text PRIMARY KEY,payload jsonb,updated_at timestamptz)`. UI Excel upload still uses localStorage; POST import accepts JSON, not XLSX files.

## Deployment rule
Do not refer to local-only APIs as working on the Vercel preview. The published response uses **top-level shipment fields**, whereas the extended local package uses `shipment` nested JSON. Normalize contracts and test before merging.

See `docs/openapi.yaml` for the current GitHub preview contract and `docs/BACKEND_HANDOVER.md` for architecture, handover, risks and acceptance checklist.


## 2026-11-28 fixtures update
Exactly three synthetic shipments, `26011240000001`, `125`, and `126`, are now implemented in both the browser UI and the GET API; each has a distinct synthetic importer, quota code, declaration, bill of lading, container(s), invoice and item lines. Values are modeled on the **field structure** of IMPORT_ORDER.xlsx but are fictional. `lib/demo-fixtures.ts` is the authoritative source. The earlier fixed 124 JSON block above is an historical sample; consult the fixture/GET response for current actual values.


## 2026-11-28 update: 14-digit simulation contract
In the current standalone repository, the GET handler accepts exactly 14 decimal digits, returns HTTP 400 with `INVALID_ACID_FORMAT` otherwise, returns 404 for unknown 14-digit identifiers and returns 200 for the three synthetic fixtures. Response includes source workbook-style `quotaCode`, `declarationNumber`, `declarationDate`, `deliveryOrder`, `commodity`, `workstation`, `customsFee`, `declaredValue`, `items`, `containerCount`. Currency is a *numeric raw source code* (`"1"`), not a proven ISO code. `exchangeRate=0` means no source rate available. Original `IMPORT_ORDER.xlsx` contains ACI values of other displayed lengths due to numeric cell formats; do not interpret the 14-digit requirement as validated for live NAFEZA. See README.
