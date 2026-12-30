"""Browser regression against actual Next.js -> .NET Gateway -> independent Mock."""
import os
import tempfile
import zipfile
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

ACI = "4158478851991234001"
KEY = os.environ["Gateway__ApiKey"]
with sync_playwright() as pw:
    browser = pw.chromium.launch(headless=True)
    page = browser.new_page()
    page.goto("http://127.0.0.1:3000", wait_until="networkidle")
    page.get_by_role("button", name="إعدادات الربط", exact=True).click()
    status = page.get_by_test_id("connection-status")
    expect(status).to_contain_text("لم يتم التحقق")
    key = page.get_by_label("Gateway API Key")
    connect = page.get_by_role("button", name="حفظ المفتاح واختبار الاتصال")
    key.fill("wrong-key-for-regression-test")
    with page.expect_response(lambda r: "/api/v1/integration/connection-test?" in r.url) as res:
        connect.click()
    assert res.value.status == 401
    expect(status).to_contain_text("مفتاح Gateway غير صحيح")
    expect(status.get_by_text("Not verified", exact=True)).to_have_count(2)

    key.fill(KEY)
    with page.expect_response(lambda r: "/api/v1/integration/connection-test?" in r.url) as res:
        connect.click()
    assert res.value.status == 200
    assert res.value.json()["mockLookupVerified"] is True
    expect(status).to_contain_text("تم التحقق من Gateway واستدعاء الشحنة من محاكي نافذة")
    expect(status.get_by_text("Verified", exact=True)).to_have_count(2)
    key.fill(KEY + "x")
    expect(status.get_by_text("Not verified", exact=True)).to_have_count(2)
    key.fill(KEY)
    connect.click()
    expect(status.get_by_text("Verified", exact=True)).to_have_count(2)

    page.get_by_role("button", name="الشحنات والاستعلام", exact=True).click()
    field = page.get_by_label("ACI ID", exact=True)
    lookup = page.get_by_role("button", name="استعلام ACI", exact=True)
    field.fill("124")
    with page.expect_response(lambda r: "/api/v1/shipments/124" in r.url) as res:
        lookup.click()
    assert res.value.status == 404
    field.fill("ABC123")
    lookup.click()
    expect(page.get_by_text("العدد المدخل بعد التنظيف:", exact=False)).to_be_visible()
    # Paste Arabic-Indic digits and bidirectional controls/spaces as a Windows Arabic user might.
    field.fill("\u200f" + ACI.translate(str.maketrans("0123456789","٠١٢٣٤٥٦٧٨٩")) + "\u200e ")
    with page.expect_response(lambda r: "/api/v1/shipments/" + ACI in r.url) as res:
        lookup.click()
    assert res.value.status == 200 and res.value.json()["acid"] == ACI
    expect(page.get_by_text("تم سحب الشحنة عبر HTTP", exact=False)).to_be_visible()
    expect(page.get_by_text("SIM-BL-M926312972", exact=True).first).to_be_visible()
    expect(field).to_have_value(ACI)
    expect(page.get_by_text("010000001", exact=True).first).to_be_visible()
    assert res.value.json()["taxRegistrationNumber"] == "010000001"

    # Check the exact unmodified 19-digit case too.
    field.fill(ACI)
    with page.expect_response(lambda r: "/api/v1/shipments/" + ACI in r.url) as res:
        lookup.click()
    assert res.value.status == 200
    page.get_by_role("button", name="محاكي Excel", exact=True).click()
    with tempfile.TemporaryDirectory() as directory:
        file = Path(directory) / "shipments.xlsx"
        with page.expect_download() as download:
            page.get_by_role("button", name="تنزيل نموذج Excel").click()
        download.value.save_as(file)
        with zipfile.ZipFile(file) as workbook:
            xml = "".join(workbook.read(p).decode() for p in workbook.namelist()
                          if p.startswith("xl/") and p.endswith(".xml"))
            assert "taxRegistrationNumber" in xml and "010000001" in xml
        page.locator('input[type="file"]').set_input_files(file)
        expect(page.get_by_text("معاينة 9 شحنة")).to_be_visible()
        expect(page.get_by_text("010000001", exact=True).first).to_be_visible()
    browser.close()
print("PASS: browser connection key verification, invalid key rejection, ACI normalization and genuine lookup")
