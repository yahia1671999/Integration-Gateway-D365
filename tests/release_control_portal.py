"""Browser verification after bidirectional_workflow.py in the isolated CI store."""
from playwright.sync_api import sync_playwright, expect

with sync_playwright() as pw:
    browser = pw.chromium.launch(headless=True)
    page = browser.new_page()
    page.goto("http://127.0.0.1:3000", wait_until="networkidle")
    page.get_by_role("button", name="الرقابة على الإفراج الجمركي", exact=True).click()
    filter = page.get_by_label("فلتر حالة الإفراج")
    filter.select_option("CUSTOMS_RELEASE_HOLD")
    expect(page.get_by_role("cell", name="9900000002026120504", exact=True)).to_be_visible()
    expect(page.get_by_role("cell", name="9900000002026120506", exact=True)).to_have_count(0)
    expect(page.get_by_text("Synthetic pending review", exact=False)).to_be_visible()
    page.get_by_label("بحث الرقابة").fill("not-found")
    expect(page.get_by_text("لا توجد شحنات مطابقة للفلتر")).to_be_visible()
    page.get_by_label("بحث الرقابة").fill("")
    filter.select_option("RESUMED")
    expect(page.get_by_role("cell", name="9900000002026120506", exact=True)).to_be_visible()
    expect(page.get_by_text("Synthetic free zone decision", exact=False)).to_be_visible()
    expect(page.get_by_text("SIM-FZ-PAY-060", exact=False)).to_be_visible()
    browser.close()
print("PASS: customs release control screen, filtering, reason, decision and settlement display")
