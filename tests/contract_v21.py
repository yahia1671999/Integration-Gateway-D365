"""Contract V2.1 acceptance against the running independent mock and gateway."""
import os,json,urllib.request,urllib.error,copy
def call(port,path,body=None):
    headers={"Content-Type":"application/json"}
    headers["X-Mock-Api-Key" if port==5090 else "X-Gateway-Api-Key"]=os.environ["Mock__ApiKey" if port==5090 else "Gateway__ApiKey"]
    req=urllib.request.Request(f"http://127.0.0.1:{port}/api/v1"+path,data=None if body is None else json.dumps(body).encode(),headers=headers)
    try:
        with urllib.request.urlopen(req,timeout=15) as r:return r.status,json.load(r)
    except urllib.error.HTTPError as e:return e.code,None
for acid in ["001234","12345678901234567890"]:
    s={"acid":acid,"importerName":"Synthetic UAT","commercialRegister":"00001","consignee":"Recipient","notify":"Notification party","status":"READY_FOR_DEDUCTION","declarationNumber":"UAT-"+acid,"bills":[{"number":f"B{i}","manifestNumber":f"M{i}","billType":"وارد"} for i in range(4)],"containers":[{"number":f"C{i}","description":"FCL","billNumber":f"B{i}"} for i in range(4)],"invoices":[{"number":f"I{i}","value":100,"currency":"USD","billNumber":f"B{i}"} for i in range(3)],"items":[{"lineNumber":1,"description":"Allowed test","hsCode":"123456","invoiceValue":100,"currency":"USD","exchangeRate":50,"finalValue":5000,"itemCategory":1,"serviceFees":12.75},{"lineNumber":2,"description":"Rationed test","hsCode":"654321","invoiceValue":200,"currency":"USD","exchangeRate":50,"finalValue":10000,"itemCategory":2,"serviceFees":0}]}
    assert call(5090,"/admin/import",{"shipments":[s]})[0]==200
    for port in [5090,5080]:
        code,r=call(port,"/shipments/"+acid)
        assert code==200 and r["acid"]==acid and r["consignee"]=="Recipient" and r["notify"]=="Notification party"
        assert len(r["bills"])==4 and len(r["invoices"])==3 and len(r["containers"])==4
        assert all(b["manifestNumber"]==f"M{i}" and b["billType"]=="وارد" for i,b in enumerate(r["bills"]))
        assert r["items"][0]["itemCategory"]==1 and r["items"][0]["serviceFees"]==12.75
        assert r["items"][1]["itemCategory"]==2 and r["items"][1]["serviceFees"]==0
    code,r=call(5080,"/integration/d365/preview",{"acid":acid,"legalEntity":"EG01","operation":"DECLARATION_READY"})
    assert code==200 and r["previewOnly"] and not r["deductionPerformed"]
    p=r["request"]["shipment"]
    assert p["acid"]==acid and p["notify"]=="Notification party" and p["bills"][3]["billType"]=="وارد" and p["items"][0]["serviceFees"]==12.75
    for category,fees in [(1,-1),(2,10),(3,0)]:
        bad=copy.deepcopy(s);bad["items"][0]["itemCategory"]=category;bad["items"][0]["serviceFees"]=fees
        assert call(5090,"/admin/import",{"shipments":[bad]})[0] in (400,422)
assert call(5080,"/shipments/ABC123")[0]==400
assert call(5080,"/shipments/4158478851991234001")[0]==200
print("PASS V2.1: variable ACI, leading zeros, 4 bills/3 invoices/4 containers, notify, bill type, categories, fees, invalid values, D365 preview and legacy lookup")
