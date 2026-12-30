"""Contract V2.1 acceptance against the running independent mock and gateway."""
import os,json,urllib.request,urllib.error,copy,uuid
mock_port = int(os.getenv("ContractMockPort", "5090"))
gateway_port = int(os.getenv("ContractGatewayPort", "5080"))

def call(port,path,body=None):
    headers={"Content-Type":"application/json"}
    headers["X-Mock-Api-Key" if port==mock_port else "X-Gateway-Api-Key"]=os.environ["Mock__ApiKey" if port==mock_port else "Gateway__ApiKey"]
    req=urllib.request.Request(f"http://127.0.0.1:{port}/api/v1"+path,data=None if body is None else json.dumps(body).encode(),headers=headers)
    try:
        with urllib.request.urlopen(req,timeout=15) as r:return r.status,json.load(r)
    except urllib.error.HTTPError as e:return e.code,None
for acid in ["001234","12345678901234567890"]:
    s={"acid":acid,"importerName":"Synthetic UAT","commercialRegister":"00001","consignee":"Recipient","notify":"Notification party","status":"READY_FOR_DEDUCTION","declarationNumber":"UAT-"+acid,"bills":[{"number":f"B{i}","manifestNumber":f"M{i}","billType":"وارد"} for i in range(4)],"containers":[{"number":f"C{i}","description":"FCL","billNumber":f"B{i}"} for i in range(4)],"invoices":[{"number":f"I{i}","value":100,"currency":"USD","billNumber":f"B{i}"} for i in range(3)],"items":[{"lineNumber":1,"description":"Allowed test","hsCode":"123456","invoiceValue":100,"currency":"USD","exchangeRate":50,"finalValue":5000,"itemCategory":1,"serviceFees":12.75},{"lineNumber":2,"description":"Rationed test","hsCode":"654321","invoiceValue":200,"currency":"USD","exchangeRate":50,"finalValue":10000,"itemCategory":2,"serviceFees":0}]}
    s["bills"][1]["manifestNumber"] = s["bills"][0]["manifestNumber"]
    s["bills"][2]["billType"] = None
    legacy = copy.deepcopy(s["items"][1])
    legacy.update(lineNumber=3, itemCategory="حقائب", serviceFees=None)
    s["items"].append(legacy)
    assert call(mock_port,"/admin/import",{"shipments":[s]})[0]==200
    for port in [mock_port,gateway_port]:
        code,r=call(port,"/shipments/"+acid)
        assert code==200 and r["acid"]==acid and r["consignee"]=="Recipient" and r["notify"]=="Notification party"
        assert len(r["bills"])==4 and len(r["invoices"])==3 and len(r["containers"])==4
        assert [(b["manifestNumber"], b["billType"]) for b in r["bills"]] == [
            ("M0", "وارد"), ("M0", "وارد"), ("M2", None), ("M3", "وارد")
        ]
        assert r["items"][0]["itemCategory"]==1 and r["items"][0]["serviceFees"]==12.75
        assert r["items"][1]["itemCategory"]==2 and r["items"][1]["serviceFees"]==0
        assert r["items"][2]["itemCategory"] is None and r["items"][2]["serviceFees"] is None
    code,r=call(gateway_port,"/integration/d365/preview",{"acid":acid,"legalEntity":"EG01","operation":"DECLARATION_READY"})
    assert code==200 and r["previewOnly"] and not r["deductionPerformed"]
    p=r["request"]["shipment"]
    assert p["acid"]==acid and p["notify"]=="Notification party" and p["bills"][3]["billType"]=="وارد" and p["items"][0]["serviceFees"]==12.75
    code, r = call(gateway_port, "/workflow/" + acid)
    assert code == 200 and r["acid"] == acid
    code, r = call(gateway_port, "/workflow/shipment-status", {
        "messageId": str(uuid.uuid4()), "acid": acid, "status": "UNDER_REVIEW"
    })
    assert code == 200 and r["acid"] == acid and r["status"] == "UNDER_REVIEW"
    for category,fees in [(1,-1),(2,10),(3,0),("unknown category",0)]:
        bad=copy.deepcopy(s);bad["items"][0]["itemCategory"]=category;bad["items"][0]["serviceFees"]=fees
        assert call(mock_port,"/admin/import",{"shipments":[bad]})[0] in (400,422)
assert call(gateway_port,"/shipments/ABC123")[0]==400
assert call(gateway_port,"/workflow/ABC123")[0]==400
assert call(gateway_port,"/shipments/4158478851991234001")[0]==200
print("PASS V2.1: variable ACI, leading zeros, 4 bills/3 invoices/4 containers, notify, bill type, categories, fees, invalid values, D365 preview and legacy lookup")
