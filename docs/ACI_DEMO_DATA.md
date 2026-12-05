# ACI Demo Data Contract — aligned with IMPORT_ORDER.xlsx

## Source observation
The uploaded workbook `IMPORT_ORDER.xlsx` contains an `ACI` column. Sampled entries show **19 decimal digits**. The spreadsheet stores these as numeric values; Excel's 15-significant-digit numeric precision limitation means the final digits cannot be trusted as exact identifiers.

## Simulation rule (current)
- **6 fictional shipments** live in `backend/IntegrationGateway.Api/Seed/demo-shipments.json`.
- Their ACI IDs are **19-digit strings**, not JavaScript numbers.
- IDs: `4158478851991234001`, `2300641321991235002`, `4406798181991236003`.
- All six are *synthetic*; do not search NAFEZA with them.
- UI lookup and Excel import require `/^\\d{19}$/`.
- GET `/api/v1/shipments/{acid}` returns 400 `INVALID_ACID_FORMAT` if not 19 digits, 404 `ACID_NOT_FOUND` for unknown 19-digit IDs, 200 for the six fixtures.
- Import XLSX ACI column as **Text** before values are typed. If source already stored 19-digit numbers with truncated/rounded digits, converting them to text cannot restore original digits.
- Gateway stores the simulation in memory or PostgreSQL; the independent mock uses its own JSON store.
- The length is based on the provided Excel and must **not** be claimed as the official live NAFEZA ACID specification.

## Demo business data
The three fixtures reflect source categories `أدوات منزلية`, `نظارات ولوازمها`, `مواد غذائية (مكرونة)`, plus historical-like invoice values, fees, ports and workstations. Invoice currency `1` is the source code and **not** an asserted ISO currency. Numbers, business identifiers and parties are fictional.

## UAT
```bash
curl -i http://localhost:3000/api/v1/shipments/4158478851991234001
curl -i http://localhost:3000/api/v1/shipments/2300641321991235002
curl -i http://localhost:3000/api/v1/shipments/4406798181991236003
curl -i http://localhost:3000/api/v1/shipments/124
```
Expected: 200, 200, 200, then 400 for invalid length. Do not interpret demo success as actual NAFEZA connectivity.

## Synthetic importer tax registration
The original three ACIs above respectively use fictional TRNs `010000001`, `010000002`, `010000003`. They are text (leading zeros retained), not verified real taxpayer identifiers. Store `taxRegistrationNumber` in the Shipments Excel tab as text. Missing legacy values remain empty, except exact original synthetic seed identities upgraded in Mock storage.

## Additional UAT shipments (2026-12-05)
| ACI | Synthetic TRN | Source status | Invoice |
|---|---|---|---|
| 9900000002026120504 | 010000004 | NOT_READY | 20,500 USD |
| 9900000002026120505 | 010000005 | UNDER_REVIEW | 18,000 EUR |
| 9900000002026120506 | 010000006 | READY_FOR_DEDUCTION | 16,200 EUR |
These are fictional identifiers and illustrative exchange rates (50 EGP/USD, 55 EGP/EUR), not live customs or FX data. Existing mock stores add these IDs only if absent at startup; existing shipments and workflow records remain intact. The Gateway MOCK list and individual ACI lookup fetch records from the independent mock source. Reset restores six fixtures and clears workflow history; do not reset merely to add these records.

## Three pre-held mock-only fixtures
| ACI | Synthetic TRN | Hold reference | Reason |
|---|---|---|---|
| 9900000002026120507 | 010000007 | SIM-HOLD-007 | مراجعة مطابقة مستندات الاستيراد مع بيانات المتعامل |
| 9900000002026120508 | 010000008 | SIM-HOLD-008 | مراجعة موقف الحصة الاستيرادية لدى المنطقة الحرة |
| 9900000002026120509 | 010000009 | SIM-HOLD-009 | استكمال مراجعة إجراءات المنطقة الحرة قبل الإفراج الجمركي |
Independent Mock now has nine original fixtures (Gateway SIMULATION retains six). Missing new mock rows and hold cases are initialized non-destructively at startup, and prior workflow cases are preserved. The status is projected from the durable hold event, not faked in the source seed. Explicit reset recreates all nine fixtures and their three initial holds. No treasury or payment fields are included in release-control records.
