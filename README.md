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
