# ACI Demo Data Contract — aligned with IMPORT_ORDER.xlsx

## Source observation
The uploaded workbook `IMPORT_ORDER.xlsx` contains an `ACI` column. Sampled entries show **19 decimal digits**. The spreadsheet stores these as numeric values; Excel's 15-significant-digit numeric precision limitation means the final digits cannot be trusted as exact identifiers.

## Simulation rule (current)
- Exactly **3 fictional shipments** live in `backend/IntegrationGateway.Api/Seed/demo-shipments.json`.
- Their ACI IDs are **19-digit strings**, not JavaScript numbers.
- IDs: `4158478851991234001`, `2300641321991235002`, `4406798181991236003`.
- All three are *synthetic*; do not search NAFEZA with them.
- UI lookup and Excel import require `/^\\d{19}$/`.
- GET `/api/v1/shipments/{acid}` returns 400 `INVALID_ACID_FORMAT` if not 19 digits, 404 `ACID_NOT_FOUND` for unknown 19-digit IDs, 200 for the three fixtures.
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
