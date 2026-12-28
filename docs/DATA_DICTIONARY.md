# Data Dictionary & API Field Mapping — NAFEZA ↔ Dynamics 365 F&O

**Document ID:** NAF-DATA-001  
**Version:** 1.0 — 2026-12-01  
**Status:** IMPLEMENTED .NET DTO TYPES + PROPOSED EXTERNAL MAPPINGS (NOT APPROVED)  
**Source of truth:** `backend/IntegrationGateway.Api/Domain.cs`, `Program.cs`, `Storage.cs`, and `Seed/demo-shipments.json` on the repository's `main` branch.

> This dictionary describes the **actual current ASP.NET Core 9 code**, not a hypothetical NAFEZA contract. The NAFEZA official schema, D365 X++ field names, legal-entity routing, currency lookup and financial deduction contract are **not yet supplied or approved**. Do not treat any proposed mapping as an implemented connection.

## 1. Conventions

| Column | Meaning |
|---|---|
| JSON Field | Field seen in JSON requests or the normalized DTO |
| C# Type | Type declared in the current .NET project |
| Example | **Fictional** example from the bundled synthetic data, unless specified otherwise |
| Validation | **Implemented in code**, not an assumed external business rule |
| Source/Target | Logical intended ownership; official external field names are **TBD** |

**Type rules:** `string` = UTF-8 text, including numeric identifiers; `int` = signed 32-bit integer; `decimal` = .NET decimal (JSON numeric values); `bool` = Boolean; `List<T>` = JSON array; `Guid` = UUID identifier; `DateTimeOffset` = timestamp with offset. These are application DTO types, **not** necessarily the SQL schema of each field.

**Required vs optional:** `ShipmentRules.Validate` is the authoritative **runtime validator** for imported/shipping data. Properties that default to `""`, `0` or `[]` in C# are **not** thereby mandatory on incoming JSON. The OpenAPI file has a `required` list; see **section 9 for discrepancies**.

## 2. Shipment DTO — `Domain.cs > Shipment` (26 properties)

| JSON field | C# type | Arabic description / الوصف | Example (synthetic) | Current validation / required |
|---|---|---|---|---|
| `acid` | `string` | رقم ACI للاستعلام | `"4158478851991234001"` | **Required**, exactly 19 decimal digits in the current .NET `^\\d{19}$` regex. Note: `\\d` matches Unicode decimal digits as well; ASCII-only validation is not yet enforced |
| `importerName` | `string` | اسم المستورد | `"شركة بورسعيد للتجارة العامة (بيانات اختبار)"` | **Required**, non-blank |
| `commercialRegister` | `string` | رقم السجل التجاري | `"SIM-CR-096041"` | **Required**, non-blank; no number/length pattern imposed |
| `taxRegistrationNumber` | `string` | رقم التسجيل الضريبي للمتعامل (TRN) | `"010000001"` (synthetic) | 9 ASCII digits if supplied; empty for legacy missing data; retain leading zeros; not the tax file or national ID |
| `quotaCode` | `string` | كود الحصة الاستيرادية | `"SIM-Q-76041"` | Optional; no specific check |
| `manifestNumber` | `string` | رقم المانيفستو/قائمة الشحن | `"SIM-MAN-826312972"` | Optional; no specific check |
| `billNumber` | `string` | رقم بوليصة الشحن | `"SIM-BL-M926312972"` | **Required**, non-blank |
| `deliveryOrder` | `string` | رقم إذن التسليم | `"SIM-DLVR-07894-2026"` | Optional |
| `loadingCountry` | `string` | دولة الشحن | `"CN"` | Optional; ISO-country validation not implemented |
| `loadingPort` | `string` | ميناء الشحن | `"Ningbo"` | Optional |
| `dischargePort` | `string` | ميناء التفريغ | `"Port Said"` | Optional |
| `shippingDate` | `string` | تاريخ الشحن | `"2026-05-21"` | Optional; **currently string, not DateTime; format/date ordering not validated** |
| `dischargeDate` | `string` | تاريخ التفريغ | `"2026-06-15"` | Optional; not date-validated |
| `containers` | `List<ContainerInfo>` | قائمة الحاويات | See §3 | Array may be empty but cannot be null in validated imports |
| `invoiceNumber` | `string` | رقم الفاتورة | `"SIM-INV-SYP7006"` | Optional |
| `invoiceValue` | `decimal` | قيمة الفاتورة | `42250` | Non-negative; defaults to 0 if omitted |
| `currency` | `string` | كود عملة الفاتورة كما ورد في المصدر | `"1"` | Optional; **`1` is not verified as USD or any ISO currency** |
| `declarationNumber` | `string` | رقم الإقرار/الشهادة الجمركية | `"SIM-DEC-07308"` | Required **only when** status = `READY_FOR_DEDUCTION` |
| `declarationDate` | `string` | تاريخ الإقرار | `"2026-06-18"` | Optional; date parse/format not checked |
| `area` | `string` | المنطقة/المجمع الجمركي | `"المنطقة الحرة ببورسعيد (اختباري)"` | Optional; no master-data validation |
| `declarant` | `string` | مقدم البيان | `"مقدم بيان تجريبي A"` | Optional |
| `commodity` | `string` | وصف المشمول/البضاعة | `"أدوات منزلية"` | Optional |
| `workstation` | `string` | محطة العمل | `"PSFZ006"` | Optional |
| `customsFee` | `decimal` | رسوم الخدمات | `32000` | No non-negative validation implemented at present |
| `declaredValue` | `decimal` | القيمة المقر عنها | `2512400` | No cross-field/value check implemented at present |
| `status` | `string` | حالة الإقرار | `"NOT_READY"` | Allowed enum only: §5; default `NOT_READY` |
| `items` | `List<DeclarationItem>` | أصناف الإقرار الجمركي | See §4 | Cannot be null; **at least one** only when `READY_FOR_DEDUCTION` |

**Owner and target:** These are canonical **Gateway** fields. NAFEZA is the *intended* source of shipment/customs information when enabled, while D365 F&O is an *intended* consumer. Neither external provider's concrete field names have been approved. Do not map `quotaCode` or `commercialRegister` to a D365 entity/table based on names alone.

## 3. Containers — `ContainerInfo`

| JSON field | C# type | Description | Synthetic example | Current validation |
|---|---|---|---|---|
| `number` | `string` | رقم الحاوية | `"SIM-CONT-124-A"` | No uniqueness/ISO 6346 enforcement in current code |
| `description` | `string` | نوع/وصف الحاوية | `"40FT General Purpose"` | No enumerated type validation |

`containers` in a shipment is an array. The search response derives `containerCount` as `containers.Count`; there is **no separate editable `ContainerCount` property** in `Shipment`.

## 4. Customs declaration lines — `DeclarationItem`

| JSON field | C# type | Arabic description | Synthetic example | Current validation |
|---|---|---|---|---|
| `lineNumber` | `int` | رقم سطر الصنف | `1` | **Positive**, must be **unique within shipment** |
| `description` | `string` | وصف الصنف | `"أدوات منزلية معدنية"` | No non-blank check currently |
| `hsCode` | `string` | بند التعريفة الجمركية HS | `"732393"` | **Non-blank**; no specific tariff length/checksum validated |
| `invoiceValue` | `decimal` | قيمة الصنف بالفاتورة | `28250` | **Non-negative** |
| `currency` | `string` | كود عملة قيمة الصنف | `"1"` | No ISO-code verification |
| `exchangeRate` | `decimal` | معامل/سعر التحويل | `0` | No positive-rate validation; **0 in demo = not sourced**, not usable for live valuation |
| `finalValue` | `decimal` | القيمة النهائية للصنف | `1680000` | No recalculation/rounding rule implemented |
| `originCountry` | `string` | بلد منشأ الصنف | `"CN"` | No ISO validation implemented |

**Financial warning:** Do not calculate final value by `invoiceValue * exchangeRate` using demo `exchangeRate=0`. The FX provider, effective date, currencies, rounding and valuation methodology must be approved separately with the finance/customs teams.

## 5. Enums and business checks

### Status values accepted by `ShipmentRules.Validate`

| Status | Meaning | Effects |
|---|---|---|
| `SHIPMENT_RECEIVED` | تم استقبال الشحنة | Valid non-ready state |
| `UNDER_REVIEW` | تحت المراجعة | Valid non-ready state |
| `NOT_READY` | غير جاهز للتخصيم | Default |
| `READY_FOR_DEDUCTION` | جاهز للتخصيم | Requires non-blank declaration number + at least 1 item; API returns `deductionEnabled=true` |
| `CUSTOMS_RELEASE_HOLD` | إيقاف مؤقت من الإفراج الجمركي | Source hold reason required; remains the same status before and after decision/referral until settlement is confirmed |
| `FREE_ZONE_PROCEDURES_COMPLETED` | تم اتخاذ إجراءات المنطقة الحرة | Accepted final decision reported by D365 after internal procedures; not customs release; deduction remains disabled until customs resumes |
| `DEDUCTED` | تم التخصيم | Read-only terminal status derived in MOCK from accepted, persisted D365 deduction approval; `deductionEnabled=false`, `deductionCompleted=true` |

- `DEDUCTED` is **not** accepted by the gateway's simulator status API. **Only Dynamics** may execute business-authorized deductions.
- `shipment.acid` must satisfy the 19-digit simulation pattern. For Excel, preserve as **TEXT**.
- `invoiceValue` and item `invoiceValue` must be ≥ 0.
- Import batch size must be **1–100 shipments**; repeating an ACI within the same batch returns 409. Existing ACI in persistent storage is **upserted**, not rejected.
- Date chronology, origin/port lookup, duplicate bill across shipments, invoice/header-to-line totals, FX-to-final-value arithmetic, item quantity, quota limit, national ID, and commercial-register validation are **not implemented**. They must not be assumed.
- All amounts are `decimal` in .NET. Rounding scale/currency rules must be set before financial production use.

## 6. API request DTOs — implemented

### `ImportRequest` → `POST /api/v1/simulator/import`

| JSON field | C# type | Meaning | Rule |
|---|---|---|---|
| `shipments` | `List<Shipment>` | شحنات للاستيراد إلى المحاكي | **1–100 entries**; each entry validated using §2–5 |

Requires `X-Gateway-Api-Key` in SIMULATION. Client XLSX upload is normalized to **JSON** in Next.js; .NET does **not** accept XLSX multipart directly.

### `ChangeStatusRequest` → `POST /api/v1/simulator/status`

| JSON field | C# type | Meaning | Rule |
|---|---|---|---|
| `acid` | `string` | معرف الشحنة | 19 decimal digits under current .NET regex (`\d`, Unicode-capable) |
| `status` | `string` | الحالة الجديدة | One of the four values in §5 |

### `D365SyncRequest` → `POST /api/v1/integration/d365/sync`

| JSON field | C# type | Meaning | Rule |
|---|---|---|---|
| `acid` | `string` | رقم ACI | 19 decimal digits under current .NET regex (`\d`, Unicode-capable) |
| `legalEntity` | `string` | كود الشركة/الكيان القانوني في D365 | Outbound connector validates **1–8 ASCII letters or numbers** |
| `operation` | `string` | نوع المزامنة | `SHIPMENT` or `DECLARATION_READY` |

The D365 connector currently *proposes* sending `{ "request": { "acid", "legalEntity", "operation", "shipment", "correlationId" } }` to a custom JSON service. This is **not** an approved X++ contract; actual X++ operation, AAD permissions and field map remain TBD. The Gateway does not authorize or post deduction.

## 7. Audit and calculated API response fields

### `AuditEntry` in `Domain.cs`

| JSON field | C# type | Description |
|---|---|---|
| `id` | `Guid` | UUID لكل عملية |
| `occurredAt` | `DateTimeOffset` | وقت التنفيذ متضمنًا فرق المنطقة الزمنية |
| `acid` | `string` | ACI أو معرّف ملخّص للعملية |
| `action` | `string` | اسم العملية مثل `ACID_LOOKUP`, `SIMULATOR_IMPORT`, `SIMULATOR_STATUS`, `D365_SYNC` |
| `result` | `string` | النتيجة مثل SUCCESS/FAILED/ACCEPTED |
| `correlationId` | `string` | معرّف تتبع مرتبط بالطلب |
| `details` | `string` | وصف مختصر بدون أسرار |

### Derived response values (not persisted as their own `Shipment` fields)

| JSON output | Type | How it is generated |
|---|---|---|
| `success` | `bool` | `true` on successful response |
| `source` | `string` | Fixed value `DOTNET_GATEWAY` |
| `containerCount` | `int` | Length of `containers` |
| `invoices` | `array` | One-element array with `number: string`, `value: decimal`, `currency: string` from shipment's flat invoice properties |
| `declarationStatus` | `string` | Derived from `Shipment.Status` |
| `deductionEnabled` | `bool` | `status == READY_FOR_DEDUCTION`; **not proof that deduction was posted** |
| `deductionCompleted` | `bool` | `status == DEDUCTED`; in MOCK, accepted reported event only, not actual posting |
| `forwarded` | `bool` | `true` on a successful D365 forwarding response |
| `d365HttpStatus` | `int` | HTTP status received from D365 service |
| `deductionPerformed` | `bool` | Always `false` on current Gateway D365 sync response |

## 8. Source mapping / Excel / Dynamics status

| Gateway field(s) | Supplied workbook `IMPORT_ORDER.xlsx` concept | Official NAFEZA JSON field | D365 F&O destination |
|---|---|---|---|
| `acid` | `ACI` | **TBD** | **TBD** |
| `quotaCode` | كود الحصة | **TBD** | **TBD** |
| `declarationNumber` | رقم الإقرار | **TBD** | **TBD** |
| `declarationDate` | تاريخ الإقرار | **TBD** | **TBD** |
| `manifestNumber` | قائمة الشحن | **TBD** | **TBD** |
| `billNumber` | البوالص | **TBD** | **TBD** |
| `deliveryOrder` | إذن التسليم | **TBD** | **TBD** |
| `invoiceNumber` | رقم الفاتورة | **TBD** | **TBD** |
| `commodity` | المشمول | **TBD** | **TBD** |
| `workstation` | محطة العمل | **TBD** | **TBD** |
| `customsFee` | رسوم الخدمات | **TBD** | **TBD** |
| `invoiceValue` | قيمة الفاتورة | **TBD** | **TBD** |
| `currency` | عملة الفاتورة (مصدر رقمي) | **TBD** | **TBD** |
| `declaredValue` | القيمة المقر عنها | **TBD** | **TBD** |
| `containers` | عدد الحاويات فقط في المرجع | **TBD** | **TBD** |
| `importerName` / `commercialRegister` | Not confirmed in 27-column import-order sheet | **TBD** | **TBD** |
| `taxRegistrationNumber` | Mock `taxRegistrationNumber` / Excel `Shipments.taxRegistrationNumber`; official source field TBD | `shipment.taxRegistrationNumber` (proposed JSON); `_shipmentJson.taxRegistrationNumber` for test X++ | Actual D365 party registration table/EDT and matching logic TBD |
| `loadingCountry` / `loadingPort` / `dischargePort` | Not confirmed in 27-column import-order sheet | **TBD** | **TBD** |
| `items[].hsCode` / `items[].originCountry` | Not confirmed in 27-column import-order sheet | **TBD** | **TBD** |
| `status` | No approved status mapping in source workbook | **TBD** | **TBD** |

**Important differences:** The workbook includes additional raw concepts such as `فئة الأصناف`, `نوع الإقرار` and `كود البنك`; these are **not all defined as Shipment DTO properties** yet. In fact the synthetic seed JSON includes `categoryCode`, `declarationTypeCode` and `invoiceCurrencyCode`, but the current C# `Shipment` model does **not** declare them, so they are not round-tripped in normalized DTO/API responses. Adding and validating those fields needs a change request and authoritative mapping, not a documentation-only assumption.

The example Excel workbook had numeric ACI cells displaying 19 digits. Excel's usual 15-significant-digit numeric precision restriction can corrupt the original trailing digits. In the current simulator, we deliberately use fictional 19-digit identifiers as strings. The production identifier length must still be formally validated against the real NAFEZA API contract.

## 9. Mandatory fields: implemented vs documented vs recommended

| Concept | Current runtime enforcement | OpenAPI declaration | Integration team action |
|---|---|---|---|
| Shipment ACI | Exactly 19 decimal digits using .NET `\\d` (Unicode digits accepted) | OpenAPI declares ASCII `[0-9]` | Align regex across implementation and contract; confirm official NAFEZA length |
| Importer name / CR | Non-blank | Marked required | Confirm real identity and legal entity matching |
| Importer TRN | 9 digits, text, or empty for legacy | Format only; no official verification | Match with legal entity/party and CR in D365; do not infer from ACI |
| Bill number | Non-blank | Marked required | Confirm 1:N bill/shipment rules |
| Containers and items | Arrays cannot be null; **may be empty** except READY requires item | Marked required | Define minimum cardinality for each workflow |
| Status | Allowed enum | Marked required; loosely described as string | Publish enum in Swagger and agree status semantics |
| Dates | strings; no parsing/chronology checks | strings without date format | Use explicit ISO date contract and validation |
| Invoice numbers / currency | Optional | Optional | Confirm cardinality and currency mapping |
| Money, FX | decimals; only invoice/line invoice nonnegative enforced | `number` in OpenAPI | Agree decimal precision, rounding and FX source |
| Container counts | Derived from collection | No persisted counter field | Confirm container identity/uniqueness |

**Recommendation (not implemented):** generate a versioned OpenAPI schema from the DTO and validation rules, align the ACI regex between .NET and OpenAPI, implement explicit request validators, canonical `DateOnly` / nullable dates as approved, currency-code mapping table, duplicate checks, and contract tests for NAFEZA ↔ Gateway ↔ X++.

## 10. Database field types in current PostgreSQL persistence

**Table `gateway_shipments`**

| Column | SQL type | Notes |
|---|---|---|
| `acid` | `varchar(19)` | Primary key |
| `payload` | `jsonb` | Stores full Shipment object (not a fully normalized shipment schema) |
| `updated_at` | `timestamptz` | Defaults to now, updated on UPSERT |

**Table `gateway_audit`**

| Column | SQL type |
|---|---|
| `id` | `uuid` PRIMARY KEY |
| `occurred_at` | `timestamptz` |
| `acid` | `text` |
| `action` | `text` |
| `result` | `text` |
| `correlation_id` | `text` |
| `details` | `text` |

Production normalization/migrations and searchable per-line item indexes are **not** implemented. Do not mistake a JSONB payload for independently typed SQL columns.

## 11. Integration design decisions still open

1. Official NAFEZA API specification: exact names, actual ACI length, response nesting, auth, field codes, events and statuses.
2. Dynamics D365 X++ service: request parameter name, response/error schema, legal entity, importer matching, receiving tables, permissions and posting workflow.
3. One-to-many structure: multiple bills, invoices, containers, declaration revisions, multi-currency and duplicate identifiers.
4. Financial rules: rate effective date, valuation, amounts, decimal scale, quota basis, reversals and reconciliation.
5. Operational controls: idempotency, retry/outbox, concurrency, privacy, production audit retention and end-to-end UAT.

**Acceptance condition:** Before enabling `Gateway__Mode=LIVE`, Integration Lead + D365 Functional + X++ Technical + NAFEZA Integration owners should approve the external mapping for every required field, plus the error, security and quota-deduction rules.

---

**Developer quick navigation:**
- Actual DTO and validation source: `backend/IntegrationGateway.Api/Domain.cs`
- API route and auth: `backend/IntegrationGateway.Api/Program.cs`
- External adapter (draft contract): `backend/IntegrationGateway.Api/Connectors.cs`
- SQL tables: `backend/IntegrationGateway.Api/Storage.cs`
- Sample values: `backend/IntegrationGateway.Api/Seed/demo-shipments.json`
- OpenAPI: `docs/openapi.yaml`
- Endpoints: `docs/API_ENDPOINTS.md`

### releaseProcedure object (MOCK projection)
| JSON field | Type | Owner / meaning |
|---|---|---|
| holdReference, holdReason | string | NAFEZA hold reference and mandatory reason |
| heldAt | datetime offset | NAFEZA hold time |
| decisionReference, decision | string or null | Final D365 decision reference and non-financial text |
| completedAt | datetime offset or null | D365 completion timestamp |
| customsResumeReference, customsResumedAt | string / datetime offset or null | NAFEZA confirmation of resumption |
Treasury referral, assessed/paid amounts, payment status, currency and receipt details stay in D365, not the releaseProcedure projection. Gateway list, lookup, declarations and D365 mapping preview use this same non-financial object. Prior local mock files remain intact; legacy completed outcomes are projected without financial fields. One hold cycle per ACI in MVP.


## Contract amendment: Date 46 and invoice cardinality

This section supersedes earlier single-invoice descriptions. Shipment and MockShipment now expose `invoices: List<InvoiceInfo>` (MockInvoice in mock), where each row has `number: string`, `value: decimal`, `currency: string`. Multiple invoices and containers are independent 1:N child lists per ACI. Invoice numbers must be unique per ACI, values nonnegative, number/currency nonblank. Legacy scalar invoiceNumber/invoiceValue/currency remain first-invoice compatibility fields, not totals; old data is read as a one-element list when populated. Never sum different currencies. Excel Invoices contains one row per invoice with repeated ACI; Declarations contains date46 and usdExchangeRateDate46.

`date46: string?` (yyyy-MM-dd) and `usdExchangeRateDate46: decimal?` (EGP for 1 USD, strictly positive) are independent import data; both absent for older shipments or both present. New certificate publications require a positive daily USD rate and date46; the published snapshot preserves both, with versioned correction. The mock accepts the explicitly supplied test rate; production source and official mapping are not approved. No automatic FX lookup, invoice conversion or item exchangeRate changes are performed. Existing certificates lacking a rate remain readable. Gateway lookup, declaration response, D365 preview and mock certificate response carry these fields. D365-to-NAFEZA approval messages remain unchanged.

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
