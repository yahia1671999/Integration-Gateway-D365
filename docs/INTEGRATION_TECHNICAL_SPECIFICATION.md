# Integration Technical Specification (ITSD) — Customs ↔ Gateway ↔ Dynamics 365 F&O
Version 2.0 • 2026-12-01 • **MOCK TEST CONTRACT — NOT OFFICIAL NAFEZA API**

## 1. Business scope and boundaries

Based on the supplied workflow "دورة إجراءات مركز الخدمات الاستيرادية داخل الدائرة الجمركية (جمارك بورسعيد غرب) – الجهاز التنفيذي للمنطقة الحرة محافظة بورسعيد", treating customs as NAFEZA.

| Phase | Owner | Integration action |
|---|---|---|
| Shipment/ACI and invoice lookup | NAFEZA | Dynamics reads shipment through Gateway |
| Search quota, compare paper/automated data, issue import declaration/permit, collect fees | Dynamics | Local ERP operations; no gateway financial posting |
| Approval after collection | Dynamics | Gateway forwards approved import declaration/payment notification to NAFEZA |
| Customs procedures and certificate items | NAFEZA | Mock publishes versioned certificate; Dynamics pulls through Gateway |
| Automated/paper comparison | Dynamics | Gateway forwards discrepancy notice to NAFEZA; corrected source certificate is published in a new revision |
| Select regulated goods, calculate rationed value, assess available quota, reinforcement/waivers/fees | Dynamics | Remain in D365; must be implemented/validated by X++/functional team |
| Approve deduction, update quota | Dynamics | Gateway forwards reported approval/result to NAFEZA; no balance calculation in the gateway |
| Print deduction statement | Dynamics | ERP report, outside mock scope |

The drawing specifies business directions, not the official NAFEZA technical interface. **Pull** of the published certificate is the chosen mock strategy. There is no automatic webhook or push from NAFEZA to D365 in this implementation. The D365 client calls the gateway. One mock workflow case per ACI, one payment approval and one final deduction approval. Multi-permit/partial deductions/reversals require a separately approved contract.

## 2. Deployment and authentication

Use the setup in [THIRD_PARTY_MOCK.md](THIRD_PARTY_MOCK.md). Both APIs target `net9.0`. For the local Dynamics development smoke test, add [IntegrationGatewayMockClient](../d365/AxClass/IntegrationGatewayMockClient.xml) to a development model and run its `main` method as a runnable class. It looks up the fictional ACI `4158478851991234001` through the Gateway on port `5080`. Successful lookups carry a `d365-` correlation ID in the Gateway audit log.

- Mock source: http://127.0.0.1:5090, header `X-Mock-Api-Key`.
- Gateway: http://127.0.0.1:5080, header `X-Gateway-Api-Key` for workflow routes.
- Portal: http://localhost:3000, enter Gateway test key in Settings.
- All newly added workflow endpoints are restricted to `Gateway__Mode=MOCK`. HTTP mock source allowed on loopback only; HTTPS for external test host. Do not use real records or publish on the internet.
- Existing live adapters remain unchanged. Official endpoint, schema, auth, and authorization must be approved before LIVE use. No new workflow endpoint sends real financial transactions.

## 3. API endpoints

Gateway base: `/api/v1`. Mock uses same workflow routes with separate authentication; its certificate publication route is administered directly on port 5090.

| ID | Method / gateway path | Direction | Trigger | Output |
|---|---|---|---|---|
| INT-01 | GET /shipments/{acid} | D365 → GW → NAFEZA → GW → D365 | ACI lookup | canonical shipment (existing) |
| INT-02 | POST /workflow/payment-approval | D365 → GW → NAFEZA | approval after payment | receipt |
| INT-03 | GET /workflow/{acid}/certificate | D365 → GW → NAFEZA → GW → D365 | certificate available/poll or explicit query | published snapshot and revision |
| INT-04 | POST /workflow/discrepancies | D365 → GW → NAFEZA | paper/automatic mismatch | receipt; opens correction |
| INT-05 | POST /workflow/deduction-approval | D365 → GW → NAFEZA | posted deduction approved by ERP | receipt (not posting) |
| MON-01 | GET /workflow/{acid} | Portal/D365 → GW → NAFEZA | monitor case | stage, payment, certificate, discrepancy, deduction, receipts |
| MON-02 | GET /workflow/import-quotas | Portal → GW → NAFEZA | review reported deductions | sum of approved `deductedAmount` by `quotaCode` and `currency` |
| INT-06 | POST /workflow/shipment-status | D365 → GW → NAFEZA | request customs certificate resend | `messageId`, `acid`, `status: SHIPMENT_RECEIVED`, and required `reason` (1–2000 characters after trimming) |
| MON-02 | GET /integration/logs | Portal → Gateway | monitor transport | gateway audit |
| MOCK-01 | POST /admin/workflow/publish-certificate (port 5090 only) | Customs mock administrator | publish original or corrected certificate | receipt |

## 4. Data dictionary for the new contract

JSON camelCase; text identifiers remain strings, monetary values are C# decimal / JSON number, revision is int, timestamps DateTimeOffset ISO 8601, message ID Guid UUID string. Fields are required unless explicitly marked optional. Format constraints are mock rules, not claims about official formats. All values in examples are synthetic.

### Common message envelope (all four POST bodies)
| Field | C# / JSON type | Rule |
|---|---|---|
| messageId | Guid / string | non-empty UUID; stable across retries |
| acid | string / string | exactly 19 ASCII digits in workflow mock |

### PaymentApproval (Dynamics source)
| Field | Type | Meaning / rule |
|---|---|---|
| legalEntity | string | ERP legal entity, nonblank max 8 characters |
| importPermitNumber | string | إذن الاستيراد, nonblank |
| importDeclarationNumber | string | إقرار الاستيراد issued by ERP, distinct from customs certificate |
| paymentReference | string | مرجع السداد, nonblank |
| paidAmount | decimal | nonnegative; reported amount only |
| currency | string | three uppercase letters, e.g. EGP; no ISO lookup |
| approvedAt | DateTimeOffset | nondefault ISO 8601 timestamp |

### CertificatePublish (NAFEZA source)
| Field | Type | Meaning / rule |
|---|---|---|
| certificateNumber | string | رقم الشهادة, nonblank |
| revision | int | first 1, then previous +1 following discrepancy |
| preliminaryNumber | string | الرقم المبدئي |
| date46 | string | تاريخ 46, validated yyyy-MM-dd |
| interestedParty | string | صاحب الشأن |
| correctionNote | string? | required for a corrected revision, optional for first |

Certificate lookup returns this metadata plus an immutable snapshot of MockShipment, including items, containers and monetary values. The source must contain a READY_FOR_DEDUCTION shipment with item lines before publishing. The source status alone is **not** publication and does not authorize deduction.

### DiscrepancyNotice (Dynamics source)
| Field | Type | Meaning / rule |
|---|---|---|
| certificateNumber | string | matches current certificate |
| revision | int | matches current revision |
| reason | string | nonblank reason, max 2000 |
| fields | List<string> | 1–50 disputed field paths |

### DeductionApproval (Dynamics source)
| Field | Type | Meaning / rule |
|---|---|---|
| certificateNumber | string | current certificate |
| revision | int | current published revision |
| importPermitNumber | string | matches approved payment/permit |
| transactionId | string | ERP transaction reference |
| quotaCode | string | ERP quota identifier |
| customsAcceptedValue | decimal | القيمة المقبولة جمركيًا |
| rationedValue | decimal | القيمة المرشدة |
| deductedAmount | decimal | reported approved deduction |
| remainingQuota | decimal | reported remaining quota |
| currency | string | three uppercase letters |
| approvedAt | DateTimeOffset | nondefault ISO timestamp |

Amounts must be nonnegative; D365 owns all arithmetic, available-balance validation and actual posting. Gateway and mock do **not** verify tax/fees or calculate deduction. Taxes, exact deduction statement layout and multi-currency rules remain D365 functional requirements.

### Receipt (mock source)
| Field | Type | Meaning |
|---|---|---|
| messageId | Guid | original message |
| operation | string | PAYMENT_APPROVAL / CERTIFICATE_PUBLICATION / DISCREPANCY / DEDUCTION_APPROVAL |
| acid | string | workflow key |
| receiptId | string | unique MOCK receipt |
| receivedAt | DateTimeOffset | source server receipt time |
| status | string | ACCEPTED: mock accepted event, not financial posting |

### Additional shipment fields
`taxRegistrationNumber` (importer TRN, 9 ASCII digits as string or empty for legacy), `consignee`, `shipmentType` (string, optional), and `items[].itemCategory` (string, optional). Excel Shipments now imports/exports `taxRegistrationNumber` as text; for other optional fields use mock JSON import. Official NAFEZA field names, category/HS lookup values and D365 table mappings TBD.

## 5. State model and idempotency

```text
AWAITING_PAYMENT_APPROVAL
  -> PAYMENT_APPROVED
  -> CERTIFICATE_PUBLISHED (revision 1)
  -> CORRECTION_REQUIRED (if discrepancy)
  -> CERTIFICATE_PUBLISHED (revision +1)
  -> DEDUCTION_APPROVED
```

- The mock workflow state is saved as a separate JSON file beside its shipment file: `shipments.json.workflow.json` (or `<Mock__DataFile>.workflow.json`). One process writes at a time; file persistence is not a production database.
- Same message ID with same normalized typed payload returns the original receipt without another operation; same ID with a different payload returns 409. A new ID does not allow a second payment/final deduction.
- A discrepancy blocks certificate retrieval/deduction until corrected. Old revision cannot be approved. Correction publishes a snapshot of the currently edited mock shipment and retains message history.
- Gateway records HTTP result with correlation ID. Receipt persistence is on the mock; gateway does not have a durable delivery queue/retry scheduler. Clients can retry the same message ID.
- `/admin/reset` restores synthetic shipments and clears workflow state; only in local test system. Two JSON files are not a distributed transaction.

## 6. Errors and response conventions

| HTTP | Example |
|---|---|
| 400 | INVALID_ACI_FORMAT, MESSAGE_ID_REQUIRED, malformed JSON |
| 401 | missing or wrong test API key |
| 403 | MOCK_MODE_REQUIRED (no LIVE use) |
| 404 | ACI_NOT_FOUND, CERTIFICATE_NOT_PUBLISHED |
| 409 | PAYMENT_APPROVAL_REQUIRED, MESSAGE_ID_CONFLICT, CORRECTION_REQUIRED, REFERENCE_MISMATCH, DEDUCTION_ALREADY_APPROVED |
| 422 | INVALID_PAYMENT_APPROVAL, INVALID_DISCREPANCY, INVALID_DEDUCTION_APPROVAL, INVALID_CERTIFICATE |
| 502 | MOCK_UPSTREAM_401, EXTERNAL_SOURCE_UNAVAILABLE, INVALID_MOCK_RESPONSE |
| 504 | EXTERNAL_SOURCE_TIMEOUT |

Application errors are JSON `{"success":false,"error":"CODE"}`; accepted posts return the receipt above. Framework malformed body/auth errors may have a different/empty body. Gateway's upstream 401/403 becomes 502.

## 7. Manual business UAT

Use ACI `4158478851991234001`. Reset only if you intend to discard local test changes.
1. Gateway lookup: obtain shipment/invoice data. Check workflow state.
2. Gateway tab **التكامل في الاتجاهين**: select payment approval, generate synthetic JSON, review, send. On Mock UI select ACI and read workflow; PAYMENT_APPROVED.
3. In Mock UI set shipment status READY_FOR_DEDUCTION. Fill certificate number SIM-CERT-001, revision 1, preliminary number, date46 and interested party; publish.
4. In Gateway workflow tab choose receive certificate; revision 1 and snapshot.
5. Send discrepancy for revision 1 from Gateway. Mock workflow shows correction required. Attempted deduction is rejected.
6. Edit source shipment in mock JSON import, publish revision 2 with correction note. Gateway pulls corrected certificate. Old revision deduction is rejected.
7. Generate synthetic deduction approval referencing revision 2 and the approved permit; send. Mock shows accepted reported result. No actual balance update or posting occurs.
8. Re-submit identical message: same receipt. Change payload but retain message ID: rejected. Check logs.
9. Automated test: `python3 tests/bidirectional_workflow.py` while both services run with environment keys; test requires clean mock workflow state for ACI.

## 8. Production handover decisions

Confirm approved source schema, credentials, secure transport, event/poll strategy, API consumers, data ownership, legal entity/quota and certificate IDs, revision semantics, reconciliation, retries/outbox, retention, authorization separation, business tax/rationing formulas, UAT and actual X++ integration. Do not treat the mock API as official or a posted transaction.


## 9. Local connection verification (Portal v0.2.1)

In the portal **إعدادات الربط**, enter the Gateway test API key, use an existing test ACI, then click **حفظ المفتاح واختبار الاتصال**. On a loopback address, the portal restores the saved test key after refresh. Use **مسح المفتاح المحفوظ** to remove it. Editing the key resets the last test result.

For the local Dynamics 365 connection test, configure Gateway User Secrets with `D365:ConnectionTestEnabled=true`, the HTTPS environment origin in `D365:BaseUrl`, and `D365:TenantId`, `D365:ClientId`, and `D365:ClientSecret`. With that setting enabled, the same portal button also verifies an authenticated `GetUserSessionInfo` call to Dynamics. The response reports the result in `d365.status` and never includes the session data or token. Shipment forwarding and business operations use separate endpoints.

For the local shipment round trip, deploy the `LocalNafezaShipmentService` and `LocalNafezaGateway` service group from `d365/`. In Development settings, set `D365:Enabled=true` and `D365:CustomServicePath=/api/services/LocalNafezaGateway/LocalNafezaShipmentService/validateShipment`. From the portal connection settings, use **إرسال شحنة تجريبية إلى Dynamics**. The keyed `POST /api/v1/integration/d365/mock-shipment` looks up the ACI in Mock NAFEZA, forwards the shipment JSON to the X++ service, and verifies the ACI returned by Dynamics. The X++ operation validates the request in memory and returns an acknowledgment.

`GET /api/v1/integration/connection-test?acid=4158478851991234001` requires `X-Gateway-Api-Key`, MOCK mode and a valid 19-digit ACI. It uses the actual configured NAFEZA connector to fetch and validate the shipment, without caching it or modifying any workflow state. A 200 response contains `gatewayAuthenticated: true`, `mockLookupVerified: true`, `acid`, `mode`, `checkedAt`, `correlationId`. 401 means bad Gateway key; 502 with NAFEZA_UPSTREAM_401 means the Gateway's upstream Mock key is wrong; 404 may mean the sample shipment is missing; 504 means timeout. This is a point-in-time check, not live monitoring or proof of official NAFEZA/D365 connectivity. The frontend normalizes Arabic-Indic/Persian digits and pasted whitespace/directional marks before validating 19 ASCII digits.

Restart Gateway and Portal after pulling this release; the mock models also changed so restart that process too. Browser regression `tests/portal_connection.py` verifies wrong and correct key, edited-key invalidation, malformed ACI, pasted Arabic-Indic ACI and ordinary ACI against actual services via the Next.js proxy. It requires Python Playwright + Chromium and running services.


### Importer TRN mapping (addendum)
NAFEZA mock shipment `taxRegistrationNumber` -> Gateway `Shipment.TaxRegistrationNumber` -> canonical lookup/declaration `taxRegistrationNumber` -> D365 proposed `request.shipment.taxRegistrationNumber` or X++ test JSON `_shipmentJson` field. Certificate snapshots carry the value at publication, not a mutable reference. The TRN identifies the importer, not the shipment; repeat values across its shipments are valid. Do not overwrite a previously published certificate or derive a TRN from CR, quota or ACI. The actual NAFEZA and D365 master data field/table and production matching/mandatory rules must be signed off. Format validation is not verification against ETA. The three synthetic fixture identifiers receive a non-destructive backfill if their original identity exactly matches and TRN is blank; other existing records require actual source input. No financial posting changes.

### Shipment completion
The existing workflow stage `DEDUCTION_APPROVED` now projects to terminal shipment status `DEDUCTED` (تم التخصيم). This is derived from the durable approval event, including historical approvals after restart, not a separate editable status field. The published certificate remains immutable. Both source and Gateway show completion; ready-for-deduction flags are false and further deduction approvals are rejected. Actual posting remains the responsibility of D365.

### Customs release control / free-zone exception workflow
1. NAFEZA publishes a temporary hold with mandatory reason, reference and time. Status = CUSTOMS_RELEASE_HOLD.
2. Decision, treasury referral and payment are entirely internal to D365. The shipment stays held externally. No waiting-payment status or intermediate decision/payment message is sent.
3. After D365 confirms its procedures, the authorized D365 sender reports a final decision through POST /workflow/free-zone-completion (ACI, hold reference, decision reference/text, completion timestamp, message ID). No financial fields or payment details in decision text. Gateway relays only this outcome. Status = FREE_ZONE_PROCEDURES_COMPLETED. In MOCK, the portal simulates this notification; it does not verify actual Dynamics payment.
4. Customs separately confirms resume; source pre-hold status is exposed again. Ordinary import approval/certificate/discrepancy conditions remain unchanged. No release or quota deduction is posted here.
5. Control screen filters held, completed and resumed shipments, showing the reason and decision without any treasury fields. Prior mock completed cases are projected from legacy data without exposing financial fields; their old local files are not deleted. One hold per ACI in MVP; actual D365 financial validation and external contracts need approval.
