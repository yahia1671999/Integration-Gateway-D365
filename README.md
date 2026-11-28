# NAFEZA Integration Gateway — isolated preview MVP

Standalone repository migrated from `Free-Zone-Import-Declaration/nafeza-gateway` on `feature/nafeza-gateway-mvp`. Run from the repository root. The original project remains untouched.

## Features
- Arabic RTL dashboard; ACID 124 lookup and shipment detail
- Excel importer with five sheets: Shipments, Containers, Invoices, Declarations, DeclarationItems
- Browser-local simulator for declaration state changes and audit entries
- API demo: GET /api/v1/health and GET /api/v1/shipments/124

## Security and status
Demo data is fictional. The browser simulator writes only to localStorage. NAFEZA and D365 are **not connected**. Do not use actual government/ERP or personal data in this public preview. Server-side persistent integration and X++ custom services require official API contracts and a secured backend.

Run `npm install && npm run dev` from the repository root.

## Three synthetic test records (2026-11-28)
The UI now includes **exactly three** fake shipping records (`124`, `125`, `126`) modeled on the structure and commodity categories in the supplied `IMPORT_ORDER.xlsx`. Fixture source: `lib/demo-fixtures.ts`. GET `/api/v1/shipments/{acid}` reads the same three fixtures; other IDs return 404. The Excel template download contains these three records in five normalized sheets; uploaded/imported browser data is still kept only in localStorage. No real NAFEZA/D365 data or integration is used.

**IMPORTANT**: The source spreadsheet contained real-looking identifiers. None of its shipment IDs, commercial registrations or customs transaction values have been copied into the test fixtures. All new IDs are clearly marked `SIM-` and are not valid official identifiers. The three-digit ACIDs are deliberately simplified for testing.

### Independent deployment on Vercel
Import `yahia1671999/Integration-Gateway-D365` as a **new** Vercel project. Framework: Next.js; Root Directory: `./` (repository root); default build: `npm run build`; production branch: `main`. Do not connect/deploy from the original Free-Zone-Import-Declaration repo. Current version is simulation-only and needs no production database secrets.


## Local deployment on Windows (new standalone repository)

Requirements: Node.js 20 LTS or 22 LTS, Git, PowerShell, free localhost port 3000.

```powershell
cd C:\\Projects
git clone https://github.com/yahia1671999/Integration-Gateway-D365.git
cd Integration-Gateway-D365
npm install
npm run dev
```

Open http://localhost:3000. Production-style local verification: `npm run build` then `npm run start` (stop the dev server first).

Test routes:
```powershell
Invoke-RestMethod http://localhost:3000/api/v1/health
Invoke-RestMethod http://localhost:3000/api/v1/shipments/26011240000001
Invoke-RestMethod http://localhost:3000/api/v1/shipments/26011250000002
Invoke-RestMethod http://localhost:3000/api/v1/shipments/26011260000003
```

### Three synthetic import order fixtures
Exactly three records are preloaded in the browser and exposed by the static demo GET endpoint. The source workbook `IMPORT_ORDER.xlsx` (87 real rows, 27 columns) informed transaction *structure and ranges*, but **no source rows or source shipment identifiers are published here**. Fixture ACIDs are illustrative 14-digit strings. The source workbook itself contains numerically stored ACI values usually displayed as 19 digits and should not be assumed to comply with the 14-digit test contract; official NAFEZA integration contract must resolve this discrepancy.

- 26011240000001: homewares; NOT_READY; 2 containers
- 26011250000002: eyewear; UNDER_REVIEW; 1 container
- 26011260000003: packaged pasta; READY_FOR_DEDUCTION; 1 container

The source field `عملة الفاتورة` uses numeric codes including `1`, `2`, and `19`; mappings to ISO currency symbols are **not verified**. The simulator preserves code `1`, and `exchangeRate=0` means *no rate supplied* rather than a valid market exchange rate. The declared values are independently synthetic and are not produced by multiplying amount by zero.

**Browser persistence:** ships/logs are stored in localStorage key `nafeza-preview-v2`. On an existing test browser, the initial fixtures may be overridden by previously imported local test data. To reset, clear this key only via browser developer tools or Site Data. Uploaded Excel data is not written to the API or shared with other browsers.

**Warnings:** The app is a simulator, without live NAFEZA/D365 connectivity, server database, API access controls, or real customs posting. Never upload actual importer or government records to the public demo.
