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