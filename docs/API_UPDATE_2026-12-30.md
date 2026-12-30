# NAFEZA contract update — 2026-12-30 (draft 2.1)
Status: development branch, not a verified deployment. MOCK/SIMULATION only; official NAFEZA mapping is not approved.

## Contract
- acid: nonempty ASCII digits as JSON string, no fixed 19-digit length; e.g. "001234" or "4158478851991234001". Preserve leading zeros. Invalid characters/empty rejected; unknown valid ID returns not found. Confirm external system length limits before LIVE.
- consignee (string): actual recipient of the shipment.
- notify (string): party notified of shipment arrival/updates; can equal consignee but separate.
- bills[].number remains unique within shipment; bills[].manifestNumber is per bill; bills[].billType (nullable string), e.g. "وارد". No assumed source default.
- items[].itemCategory: integer 1 (مسموح / Allowed), 2 (مرشد / Rationed); legacy unclassified null. Legacy Arabic/English labels and numeric strings accepted by converter; output numeric. Unknown values rejected.
- items[].serviceFees: nullable decimal in .NET, Real in D365; nonnegative; positive value allowed only for category 1. New allowed rows should explicitly provide a value, including 0 where appropriate. Legacy missing fees remain null; current draft does not enforce presence. Category 2 sends 0 or null. Currency assumption EGP, per line; not a rate, not calculated by Gateway. Confirm source contract.
- Multiple bills/invoices/containers, optional billNumber links and derived customsAcceptedValue unchanged. No financial posting changes.

## Routes
Existing /api/v1/shipments/{acid}, /declarations/{id}, /simulator/import, /integration/d365/preview and MOCK workflow routes remain. Mock JSON import through existing admin endpoint. Gateway local :5080, Mock :5090. Use respective keys; never include real data in public demo.

## D365 Customs mapping

| API field | D365 control and value |
| --- | --- |
| `acid` | `PAR_PermitIntegrationData_AciIdNum` displays the text identifier. D365 validates against the existing 50-character ACI field before saving. |
| `consignee` | `PAR_ShippingAndPorts_Consignee` reads the shipment's Consignee. |
| `notify` | `PAR_ShippingAndPorts_Notify` reads the shipment's Notify party. |
| `bills[].number` | `PermitDeclarationShipmentBillNumber` displays each bill number. |
| `bills[].manifestNumber` | `ShipmentBillManifestNumber` displays the manifest for each bill. |
| `bills[].billType` | `ShipmentBillType` displays the supplied type or is blank when absent. |
| `items[].itemCategory` | `NafezaItem_ApiDeclarationKind` displays Allowed or Rationed. Legacy goods descriptions leave the classification blank. |
| `items[].serviceFees` | The shipment snapshot retains the fee per line in EGP. `PAR_NafezaFactoringShipment.AuthorityFees` stores their total for the hidden `AuthorityFeesDisplay` control. |

## Release gates
Compile both .NET apps and Next.js; run integration and regression tests with 6-, 19-, and 20-digit IDs, leading zeros, invalid inputs, duplicate bills, allowed/rationed items, old data, Excel roundtrip, certificate publication/immutability, workflow and D365 X++ build. Review data migration and remaining hard-coded limits; validate OpenAPI and actual mappings. Do not merge/deploy without passing checks. No official live deployment claimed.
