"""Actual HTTP integration: start mock + gateway in MOCK mode before executing."""
import json
import urllib.request
import urllib.error
import uuid
import os
from datetime import datetime, timezone

MOCK = "http://127.0.0.1:5090/api/v1"
GW = "http://127.0.0.1:5080/api/v1"
MK = os.environ["Mock__ApiKey"]
GK = os.environ["Gateway__ApiKey"]
ACI = "4158478851991234001"

def call(base, path, payload=None, expected=200, auth=True):
    headers = {"Content-Type": "application/json"}
    if auth:
        headers["X-Mock-Api-Key" if base == MOCK else "X-Gateway-Api-Key"] = MK if base == MOCK else GK
    req = urllib.request.Request(base + path, data=None if payload is None else json.dumps(payload).encode(), headers=headers)
    try:
        with urllib.request.urlopen(req, timeout=20) as res:
            status, raw = res.status, res.read()
    except urllib.error.HTTPError as ex:
        status, raw = ex.code, ex.read()
    assert status == expected, (path, status, expected, raw)
    return json.loads(raw) if raw else {}

def msg(**fields):
    return dict(messageId=str(uuid.uuid4()), acid=ACI, **fields)

def now():
    return datetime.now(timezone.utc).isoformat()

# Exercise the contract from the change request with three currencies under one ACI.
cr_aci = "9900000002026121301"
parts = {"declarationYear": 2026, "declarationPart2": "614", "declarationPart3": "01",
         "declarationPart4": "318516", "declarationPart5": "ب", "declarationPart6": "ر"}
preliminary = "ش" * 200
cr_shipment = {
    "acid": cr_aci, "importerName": "Synthetic importer", "commercialRegister": "CR-UAT",
    "billNumber": "BOL-UAT", "date46": "2026-12-13", "usdExchangeRateDate46": 49.75,
    **parts, "preliminaryNumber": preliminary, "customsAcceptedValue": 999,
    "invoices": [
        {"number": "INV-001", "value": 15000, "currency": "USD"},
        {"number": "INV-002", "value": 8500.25, "currency": "EUR"},
        {"number": "INV-003", "value": 42000, "currency": "CNY"},
    ],
    "containers": [
        {"number": "SIM-CONT-001", "description": "40 FT General Purpose"},
        {"number": "SIM-CONT-002", "description": "20 FT General Purpose"},
        {"number": "SIM-CONT-003", "description": "40 FT High Cube"},
    ],
    "items": [
        {"lineNumber": 1, "hsCode": "610910", "finalValue": 0.1},
        {"lineNumber": 2, "hsCode": "610910", "finalValue": 0.2},
    ],
}
for invalid in (
    dict(cr_shipment, preliminaryNumber=preliminary + "ش"),
    dict(cr_shipment, declarationYear=None),
    dict(cr_shipment, declarationPart3=None),
    dict(cr_shipment, usdExchangeRateDate46=0),
    dict(cr_shipment, date46="2026-02-30"),
    dict(cr_shipment, invoices=cr_shipment["invoices"] + [
        {"number": " inv-001 ", "value": 1, "currency": "EGP"}
    ]),
    dict(cr_shipment, containers=cr_shipment["containers"] + [
        {"number": " sim-cont-001 ", "description": "Duplicate"}
    ]),
):
    call(MOCK, "/admin/import", {"shipments": [invalid]}, expected=422)

call(MOCK, "/admin/import", {"shipments": [cr_shipment]})
for _ in range(2):
    mapped = call(GW, "/shipments/" + cr_aci)
    assert mapped["containerCount"] == 3
    for field in ("date46", "usdExchangeRateDate46", "invoices", "containers"):
        assert mapped[field] == cr_shipment[field]
assert sum(row["acid"] == cr_aci for row in call(GW, "/shipments")["shipments"]) == 1
legacy = call(GW, "/shipments/2300641321991235002")
assert len(legacy["invoices"]) == legacy["containerCount"] == 1
print("PASS: Date 46 rate, three independent invoices and containers, invalid data rejection, repeated lookup")
preview = call(GW, "/integration/d365/preview",
               {"acid": cr_aci, "legalEntity": "EG01", "operation": "SHIPMENT"})["request"]["shipment"]
assert legacy["declarationYear"] is None and legacy["preliminaryNumber"] is None
for shipment in (call(MOCK, "/shipments/" + cr_aci), mapped, preview):
    assert all(shipment[key] == value for key, value in parts.items())
    assert shipment["preliminaryNumber"] == preliminary
    assert shipment["customsAcceptedValue"] == 0.3
print("PASS: Six customs declaration components, preliminary limit, read-only decimal total across source and Dynamics payload")

# Multiple bills per ACI, independent invoice values and optional associations.
bills = [{"number":"BOL-UAT-A","manifestNumber":"M-101"},{"number":"BOL-UAT-B","manifestNumber":"M-102"}]
multi = dict(cr_shipment, billNumber="", bills=bills,
             invoices=[dict(i,billNumber=bills[n%2]["number"]) for n,i in enumerate(cr_shipment["invoices"])],
             containers=[dict(c,billNumber=bills[n%2]["number"]) for n,c in enumerate(cr_shipment["containers"])])
for invalid in (dict(multi,bills=[]),dict(multi,bills=bills+[{"number":" bol-uat-a "}]),
                dict(multi,invoices=[dict(multi["invoices"][0],billNumber="UNKNOWN")]),
                dict(multi,containers=[dict(multi["containers"][0],billNumber="UNKNOWN")])):
    call(MOCK,"/admin/import",{"shipments":[invalid]},expected=422)
call(MOCK,"/admin/import",{"shipments":[multi]})
multi_lookup=call(GW,"/shipments/"+cr_aci)
multi_preview=call(GW,"/integration/d365/preview",{"acid":cr_aci,"legalEntity":"EG01","operation":"SHIPMENT"})["request"]["shipment"]
for row in (call(MOCK,"/shipments/"+cr_aci),multi_lookup,multi_preview):
    assert row["billNumber"]=="BOL-UAT-A" and row["billCount"]==2
    assert [b["number"] for b in row["bills"]]==["BOL-UAT-A","BOL-UAT-B"]
    assert row["bills"][1]["manifestNumber"]=="M-102"
    assert row["invoices"]==multi["invoices"] and row["containers"]==multi["containers"]
assert legacy["billCount"]==1 and legacy["bills"][0]["number"]==legacy["billNumber"]
print("PASS: multiple bills, legacy bill fallback, invoice/container associations and Dynamics preview")
# Read the independent source, then simulate Dynamics sending payment approval.
source = call(MOCK, "/shipments/" + ACI)
assert source["taxRegistrationNumber"] == "010000001"
call(MOCK, "/admin/tax-registration", {"acid": ACI, "taxRegistrationNumber": "invalid"}, expected=422)
call(MOCK, "/admin/tax-registration", {"acid": ACI, "taxRegistrationNumber": "010000001"}, expected=401, auth=False)
assert call(MOCK, "/admin/tax-registration", {"acid": ACI, "taxRegistrationNumber": "010000001"})["taxRegistrationNumber"] == "010000001"
assert call(GW, "/shipments/" + ACI)["taxRegistrationNumber"] == "010000001"
preview = call(GW, "/integration/d365/preview", {"acid": ACI, "legalEntity": "EG01", "operation": "SHIPMENT"})
assert preview["request"]["shipment"]["taxRegistrationNumber"] == "010000001"
assert call(GW, "/workflow/" + ACI)["stage"] == "AWAITING_PAYMENT_APPROVAL"
call(GW, "/workflow/" + ACI, expected=401, auth=False)
call(GW, "/workflow/" + ACI + "/certificate", expected=404)
cert = msg(certificateNumber="SIM-CERT-001", revision=1, preliminaryNumber="SIM-PRE-001",
           date46="2026-12-01", usdExchangeRateDate46=49.75, interestedParty="Synthetic importer", correctionNote="")
call(MOCK, "/admin/workflow/publish-certificate", cert, expected=409)
pay = msg(legalEntity="EG01", importPermitNumber="SIM-PERMIT-001", importDeclarationNumber="SIM-IMPORT-001",
          paymentReference="SIM-PAY-001", paidAmount=100, currency="EGP", approvedAt=now())
receipt = call(GW, "/workflow/payment-approval", pay)
assert receipt["status"] == "ACCEPTED"
assert call(GW, "/workflow/payment-approval", pay)["receiptId"] == receipt["receiptId"]
call(GW, "/workflow/payment-approval", dict(pay, paidAmount=999), expected=409)
assert call(MOCK, "/workflow/" + ACI)["stage"] == "PAYMENT_APPROVED"
resend = msg(status="SHIPMENT_RECEIVED")
call(GW, "/workflow/shipment-status", resend, expected=422)
call(GW, "/workflow/shipment-status", dict(resend, reason="   "), expected=422)
reason = "يرجى تصحيح وصف الصنف"
assert call(GW, "/workflow/shipment-status", dict(resend, reason=f" {reason} "))["reason"] == reason
assert call(MOCK, "/shipments/" + ACI)["reason"] == reason
assert call(GW, "/shipments/" + ACI)["reason"] == reason
# Customs publishes a versioned snapshot; old status API alone is not publication.
call(MOCK, "/admin/status", dict(acid=ACI, status="DEDUCTED"), expected=409)
call(MOCK, "/admin/status", dict(acid=ACI, status="READY_FOR_DEDUCTION"))
assert call(GW, "/shipments/" + ACI).get("reason") is None
# Add independent invoice and container rows on the same ACI before publication.
shipment = call(MOCK, "/shipments/" + ACI)
call(MOCK, "/admin/declaration-parts", dict(acid=ACI, **dict(parts,declarationPart6="")), expected=422)
call(MOCK, "/admin/declaration-parts", dict(acid=ACI, **parts))
shipment = call(MOCK, "/shipments/" + ACI)
assert all(shipment[k] == v for k,v in parts.items())
assert shipment["customsAcceptedValue"] == sum(i["finalValue"] for i in shipment["items"])
assert shipment["deductionApprovalMessageId"] is None
call(MOCK,"/admin/import",{"shipments":[dict(shipment,deductionApprovalMessageId=str(uuid.uuid4()))]},expected=409)
original_invoice = shipment["invoices"][0]
original_rate = shipment["items"][0]["exchangeRate"]
shipment["invoices"].append({"number":"SIM-SECOND-INVOICE","value":123.45,"currency":"EUR"})
shipment["containers"].append({"number":"SIM-EXTRA-CONTAINER","description":"20FT"})
call(MOCK, "/admin/import", {"shipments":[shipment]})
mapped = call(GW, "/shipments/" + ACI)
assert mapped["invoices"] == shipment["invoices"] and mapped["containers"] == shipment["containers"]
assert mapped["containerCount"] == len(shipment["containers"])
assert all(mapped[k] == v for k,v in parts.items())
assert mapped["customsAcceptedValue"] == shipment["customsAcceptedValue"]
preview = call(GW, "/integration/d365/preview", {"acid":ACI,"legalEntity":"EG01","operation":"SHIPMENT"})
assert preview["request"]["shipment"]["invoices"] == shipment["invoices"]
call(MOCK, "/admin/workflow/publish-certificate", dict(cert, usdExchangeRateDate46=0), expected=422)
call(MOCK, "/admin/workflow/publish-certificate", cert)
read = call(GW, "/workflow/" + ACI + "/certificate")
assert read["shipment"]["taxRegistrationNumber"] == "010000001"
assert read["certificate"]["revision"] == 1 and read["shipment"]["acid"] == ACI and read["shipment"]["items"]
assert read["certificate"]["usdExchangeRateDate46"] == 49.75
assert read["shipment"]["preliminaryNumber"] == cert["preliminaryNumber"]
assert all(read["shipment"][k] == v for k,v in parts.items())
assert read["shipment"]["date46"] == "2026-12-01" and read["shipment"]["usdExchangeRateDate46"] == 49.75
assert read["shipment"]["invoices"][0] == original_invoice
assert read["shipment"]["invoices"][1]["currency"] == "EUR"
assert read["shipment"]["items"][0]["exchangeRate"] == original_rate
assert call(GW, "/shipments/" + ACI)["usdExchangeRateDate46"] == 49.75
notice = msg(certificateNumber="SIM-CERT-001", revision=1, reason="Test description mismatch", fields=["items[0].description"])
call(GW, "/workflow/discrepancies", notice)
assert call(MOCK, "/workflow/" + ACI)["stage"] == "CORRECTION_REQUIRED"
call(GW, "/workflow/" + ACI + "/certificate", expected=409)
deduction = msg(certificateNumber="SIM-CERT-001", revision=1, importPermitNumber="SIM-PERMIT-001",
                transactionId="SIM-TXN-001", quotaCode="SIM-Q-76041", customsAcceptedValue=1000,
                rationedValue=500, deductedAmount=500, remainingQuota=1500, currency="EGP", approvedAt=now())
call(GW, "/workflow/deduction-approval", deduction, expected=409)
# Revise the source record, publish a new immutable snapshot.
shipment = call(MOCK, "/shipments/" + ACI)
shipment["items"][0]["description"] = "Corrected synthetic item"
call(MOCK, "/admin/import", {"shipments": [shipment]})
cert2 = dict(cert, messageId=str(uuid.uuid4()), revision=2, correctionNote="Corrected item description",
             date46="2026-12-02", usdExchangeRateDate46=50.25)
call(MOCK, "/admin/workflow/publish-certificate", cert2)
read = call(GW, "/workflow/" + ACI + "/certificate")
assert read["shipment"]["taxRegistrationNumber"] == "010000001"
assert read["certificate"]["revision"] == 2
assert read["shipment"]["invoices"] == shipment["invoices"]
assert read["shipment"]["containers"] == shipment["containers"]
assert read["shipment"]["date46"] == "2026-12-02"
assert read["shipment"]["usdExchangeRateDate46"] == 50.25
assert read["shipment"]["items"][0]["exchangeRate"] == original_rate
assert call(GW, "/shipments/" + ACI)["usdExchangeRateDate46"] == 50.25
assert read["shipment"]["items"][0]["description"] == "Corrected synthetic item"
call(GW, "/workflow/deduction-approval", deduction, expected=409)
deduction["revision"] = 2
call(GW, "/workflow/import-quotas", expected=401, auth=False)
call(GW, "/workflow/deduction-approval", dict(deduction, quotaCode="SIM-WRONG-QUOTA"), expected=409)
assert call(GW, "/workflow/import-quotas")["quotas"] == []
r = call(GW, "/workflow/deduction-approval", deduction)
assert call(GW, "/workflow/deduction-approval", deduction)["receiptId"] == r["receiptId"]
call(GW, "/workflow/deduction-approval", dict(deduction, messageId=str(uuid.uuid4())), expected=409)
assert call(GW, "/workflow/import-quotas")["quotas"] == [
    {"quotaCode": "SIM-Q-76041", "currency": "EGP", "totalDeductedAmount": 500}
]
final = call(MOCK, "/workflow/" + ACI)
assert final["stage"] == "DEDUCTION_APPROVED" and final["testOnly"] and final["deductionCompleted"]
completed = call(GW, "/shipments/" + ACI)
assert completed["declarationStatus"] == "DEDUCTED" and completed["deductionCompleted"] and not completed["deductionEnabled"]
assert completed["deductionApprovalMessageId"] == deduction["messageId"]
assert datetime.fromisoformat(completed["deductionApprovedAt"]) == datetime.fromisoformat(deduction["approvedAt"])
assert completed["preliminaryNumber"] == cert["preliminaryNumber"]
assert completed["customsAcceptedValue"] == sum(i["finalValue"] for i in completed["items"])
assert call(MOCK, "/shipments/" + ACI)["status"] == "DEDUCTED"
for base in (MOCK, GW):
    assert next(x for x in call(base, "/shipments")["shipments"] if x["acid"] == ACI)["status"] == "DEDUCTED"
    decl = call(base, "/declarations/" + completed["declarationNumber"])
    assert decl["status"] == "DEDUCTED" and not decl["deductionEnabled"] and decl["deductionCompleted"]
    assert decl["deductionApprovalMessageId"] == deduction["messageId"]
    assert all(decl[k] == v for k,v in parts.items())
assert call(GW, "/workflow/" + ACI + "/certificate")["shipment"]["status"] == "READY_FOR_DEDUCTION"
call(MOCK, "/admin/status", dict(acid=ACI, status="READY_FOR_DEDUCTION"), expected=409)
call(MOCK, "/admin/import", {"shipments": [shipment]}, expected=409)
call(GW, "/integration/d365/preview", {"acid": ACI, "legalEntity": "EG01", "operation": "DECLARATION_READY"}, expected=409)
print("PASS: six declaration components, preliminary number, summed customs final values, approval ID and timestamp")
print("PASS: DEDUCTED projection, API flags, immutable certificate, blocked rollback and duplicate deduction")
assert len(final["messages"]) == 5
assert call(GW, "/workflow/" + ACI)["deduction"]["transactionId"] == "SIM-TXN-001"
logs = call(GW, "/integration/logs")["logs"]
assert any(x["action"] == "DEDUCTION_APPROVAL" and x["result"] == "ACCEPTED" for x in logs)
print("PASS: payment approval -> certificate -> discrepancy -> correction -> deduction receipt; duplicate/stale rejection.")


# Extra synthetic UAT fixtures: validate independent source, gateway mapping and identity.
extra = [
    ("9900000002026120504", "010000004", "NOT_READY", 20500, "USD"),
    ("9900000002026120505", "010000005", "UNDER_REVIEW", 18000, "EUR"),
    ("9900000002026120506", "010000006", "READY_FOR_DEDUCTION", 16200, "EUR"),
]
for aci, trn, status, value, currency in extra:
    source = call(MOCK, "/shipments/" + aci)
    mapped = call(GW, "/shipments/" + aci)
    assert source["taxRegistrationNumber"] == mapped["taxRegistrationNumber"] == trn
    assert source["status"] == mapped["declarationStatus"] == status
    assert source["invoiceValue"] == value and source["currency"] == currency
    assert sum(x["invoiceValue"] for x in source["items"]) == value
    assert sum(x["finalValue"] for x in source["items"]) == source["declaredValue"]
    assert call(GW, "/workflow/" + aci)["stage"] == "AWAITING_PAYMENT_APPROVAL"
    preview = call(GW, "/integration/d365/preview", {"acid": aci, "legalEntity": "EG01", "operation": "SHIPMENT"})
    assert preview["request"]["shipment"]["taxRegistrationNumber"] == trn
print("PASS: three extra independent UAT shipments, TRN, financial sample totals and D365 mapping")


# Customs release control: only the final Dynamics outcome crosses the boundary.
from datetime import timedelta
HOLD_ACI = "9900000002026120506"
def event(**fields):
    return dict(messageId=str(uuid.uuid4()), acid=HOLD_ACI, **fields)
held_at = datetime.now(timezone.utc)
hold = event(holdReference="SIM-HOLD-060", holdReason="Synthetic inspection referral", heldAt=held_at.isoformat())
call(MOCK, "/admin/status", {"acid":HOLD_ACI,"status":"CUSTOMS_RELEASE_HOLD"}, expected=409)
call(MOCK, "/admin/workflow/release-hold", dict(hold, holdReason=""), expected=422)
receipt=call(MOCK,"/admin/workflow/release-hold",hold)
assert call(MOCK,"/admin/workflow/release-hold",hold)["receiptId"]==receipt["receiptId"]
assert call(GW,"/shipments/"+HOLD_ACI)["declarationStatus"]=="CUSTOMS_RELEASE_HOLD"
call(GW,"/workflow/deduction-approval",dict(deduction,acid=HOLD_ACI,messageId=str(uuid.uuid4())),expected=409)
call(MOCK,"/admin/status",{"acid":HOLD_ACI,"status":"READY_FOR_DEDUCTION"},expected=409)
call(GW,"/integration/d365/preview",{"acid":HOLD_ACI,"legalEntity":"EG01","operation":"DECLARATION_READY"},expected=409)
completion=event(holdReference=hold["holdReference"],decisionReference="SIM-FZ-DEC-060",
    decision="Synthetic free zone decision",completedAt=(held_at+timedelta(seconds=2)).isoformat())
resume=event(holdReference=hold["holdReference"],customsResumeReference="SIM-RESUME-060",
    resumedAt=(held_at+timedelta(seconds=3)).isoformat())
draft=event(holdReference=hold["holdReference"],decisionReference=completion["decisionReference"],
    decision="Committee notes for review",completedAt=None)
draft_receipt=call(GW,"/workflow/free-zone-completion",draft)
assert call(GW,"/workflow/free-zone-completion",draft)["receiptId"]==draft_receipt["receiptId"]
pending=call(GW,"/shipments/"+HOLD_ACI)
assert pending["declarationStatus"]=="CUSTOMS_RELEASE_HOLD"
assert pending["releaseProcedure"]["decision"]==draft["decision"]
assert pending["releaseProcedure"]["completedAt"] is None
assert call(GW,"/workflow/"+HOLD_ACI)["freeZoneCompletion"] is None
call(MOCK,"/admin/workflow/release-resume",resume,expected=409)
call(GW,"/workflow/free-zone-completion",completion,expected=401,auth=False)
call(GW,"/workflow/free-zone-completion",dict(completion,holdReference="OTHER"),expected=409)
call(GW,"/workflow/free-zone-completion",dict(completion,decision=""),expected=422)
for extra_field in ("treasuryReference","amountDue","paymentReference","paidAmount","currency","paidAt"):
    call(GW,"/workflow/free-zone-completion",dict(completion,**{extra_field:"NOT_ALLOWED"}),expected=400)
assert call(GW,"/workflow/"+HOLD_ACI)["stage"]=="CUSTOMS_RELEASE_HOLD"
assert call(GW,"/shipments/"+HOLD_ACI)["declarationStatus"]=="CUSTOMS_RELEASE_HOLD"
receipt=call(GW,"/workflow/free-zone-completion",completion)
assert call(GW,"/workflow/free-zone-completion",completion)["receiptId"]==receipt["receiptId"]
call(GW,"/workflow/free-zone-completion",dict(completion,messageId=str(uuid.uuid4())),expected=409)
row=call(GW,"/shipments/"+HOLD_ACI)
assert row["declarationStatus"]=="FREE_ZONE_PROCEDURES_COMPLETED" and not row["deductionEnabled"]
assert row["releaseProcedure"]["holdReason"]==hold["holdReason"]
assert row["releaseProcedure"]["decisionReference"]==completion["decisionReference"]
for base in (MOCK,GW):
    source=call(base,"/shipments/"+HOLD_ACI)
    procedure=source["releaseProcedure"]
    assert procedure["decision"]==completion["decision"]
    assert not {"treasuryReference","amountDue","paymentReference","paidAmount","currency","paidAt"} & procedure.keys()
    state=call(base,"/workflow/"+HOLD_ACI)
    assert state["freeZoneCompletion"]["decisionReference"]==completion["decisionReference"]
    assert "freeZonePayment" not in state and "freeZoneDecision" not in state
    assert not {"treasuryReference","amountDue","paymentReference","paidAmount","currency","paidAt"} & state["freeZoneCompletion"].keys()
assert call(GW,"/declarations/"+row["declarationNumber"])["status"]=="FREE_ZONE_PROCEDURES_COMPLETED"
assert next(x for x in call(GW,"/shipments")["shipments"] if x["acid"]==HOLD_ACI)["status"]=="FREE_ZONE_PROCEDURES_COMPLETED"
call(GW,"/integration/d365/preview",{"acid":HOLD_ACI,"legalEntity":"EG01","operation":"DECLARATION_READY"},expected=409)
call(MOCK,"/admin/status",{"acid":HOLD_ACI,"status":"READY_FOR_DEDUCTION"},expected=409)
call(MOCK,"/admin/workflow/release-resume",resume)
row=call(GW,"/shipments/"+HOLD_ACI)
assert row["declarationStatus"]=="READY_FOR_DEDUCTION" and row["releaseProcedure"]["customsResumeReference"]==resume["customsResumeReference"]
assert not call(GW,"/workflow/"+HOLD_ACI)["releaseBlocked"]
HOLD_ACI="9900000002026120504"
call(MOCK,"/admin/workflow/release-hold",event(holdReference="SIM-HOLD-040",holdReason="Synthetic pending review",heldAt=now()))
HOLD_ACI="9900000002026120505"
hold2=event(holdReference="SIM-HOLD-050",holdReason="Synthetic fee referral",heldAt=held_at.isoformat())
call(MOCK,"/admin/workflow/release-hold",hold2)
call(GW,"/workflow/free-zone-completion",event(holdReference=hold2["holdReference"],decisionReference="SIM-FZ-DEC-050",
    decision="Synthetic completed decision",completedAt=(held_at+timedelta(seconds=2)).isoformat()))
assert call(GW,"/shipments/"+HOLD_ACI)["declarationStatus"]=="FREE_ZONE_PROCEDURES_COMPLETED"
print("PASS: decision-only customs release control, financial fields rejected, duplicate rejection, explicit customs resume")

# Three pre-held synthetic shipments are initialized in the independent workflow store.
for aci, trn, ref in [("9900000002026120507","010000007","SIM-HOLD-007"),
                      ("9900000002026120508","010000008","SIM-HOLD-008"),
                      ("9900000002026120509","010000009","SIM-HOLD-009")]:
    src=call(MOCK,"/shipments/"+aci)
    mapped=call(GW,"/shipments/"+aci)
    assert src["status"]==mapped["declarationStatus"]=="CUSTOMS_RELEASE_HOLD"
    assert src["taxRegistrationNumber"]==mapped["taxRegistrationNumber"]==trn
    assert mapped["releaseProcedure"]["holdReference"]==ref and mapped["releaseProcedure"]["holdReason"]
    assert not mapped["deductionEnabled"]
    state=call(GW,"/workflow/"+aci)
    assert state["stage"]=="CUSTOMS_RELEASE_HOLD" and state["releaseBlocked"]
    assert state["freeZoneCompletion"] is None
    assert len(state["messages"])==1 and state["messages"][0]["operation"]=="CUSTOMS_RELEASE_HOLD"
print("PASS: three pre-held synthetic shipments, reasons and stable workflow receipts")
