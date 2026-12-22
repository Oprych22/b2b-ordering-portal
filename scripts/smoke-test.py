#!/usr/bin/env python3
"""
End-to-end check of one running client deployment, over HTTP, as real users would do it:
staff signs in and invites a buyer, the buyer sets a password from the emailed link,
orders through the quick-order pad, and staff sees and exports the order.

Needs a demo client (scripts/new-client.sh demo "Demo Wholesale" --demo) and Mailpit.
Usage: python3 -I scripts/smoke-test.py [base_url] [mailpit_url]
"""
import http.cookiejar, json, re, sys, time, urllib.parse, urllib.request
from urllib.error import HTTPError

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://demo.localhost:8180"
MAIL = sys.argv[2] if len(sys.argv) > 2 else "http://127.0.0.1:8125"
TOKEN = re.compile(r'name="__RequestVerificationToken" type="hidden" value="([^"]+)"')


class Session:
    def __init__(self):
        self.opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))

    def get(self, path):
        with self.opener.open(BASE + path) as r:
            return r.read().decode()

    def post(self, path, form_page, fields):
        token = TOKEN.search(self.get(form_page)).group(1)
        pairs = list(fields.items()) if isinstance(fields, dict) else list(fields)
        data = urllib.parse.urlencode(pairs + [("__RequestVerificationToken", token)]).encode()
        try:
            with self.opener.open(BASE + path, data) as r:
                return r.geturl(), r.read()
        except HTTPError as e:
            return e.geturl(), e.read()


def step(text):
    print(f"  ok  {text}")


def check(condition, text):
    if not condition:
        sys.exit(f"FAIL  {text}")
    step(text)


def latest_email(to):
    for _ in range(20):
        with urllib.request.urlopen(f"{MAIL}/api/v1/search?query={urllib.parse.quote('to:' + to)}") as r:
            messages = json.load(r)["messages"]
        if messages:
            with urllib.request.urlopen(f"{MAIL}/api/v1/message/{messages[0]['ID']}") as r:
                return json.load(r)
        time.sleep(0.5)
    sys.exit(f"FAIL  no email to {to}")


buyer_email = f"smoke-{int(time.time())}@acme.test"

staff = Session()
url, _ = staff.post("/Admin/Login", "/Admin/Login", {"Email": "admin@demo.test", "Password": "demo-password"})
check(url.endswith("/Admin"), "staff signs in to the back office")

customers = staff.get("/Admin/Customers")
acme_id = re.search(r'Acme Packaging.*?name="CompanyId" value="([0-9a-f-]+)"', customers, re.S).group(1)
url, body = staff.post("/Admin/Customers?handler=Invite", "/Admin/Customers",
                       {"CompanyId": acme_id, "InviteEmail": buyer_email, "CanSeePrices": "true"})
check(b"Invitation sent" in body, f"staff invites {buyer_email} to Acme Packaging")

mail = latest_email(buyer_email)
link = re.search(r"https?://\S+/Account/SetPassword\?token=\S+", mail["Text"]).group(0)
check(True, "invitation email arrives in Mailpit with a set-password link")

buyer = Session()
path = urllib.parse.urlsplit(link)
form_page = f"{path.path}?{path.query}"
url, _ = buyer.post(form_page, form_page, {"Password": "smoke-test-pass", "Confirm": "smoke-test-pass"})
check(url.endswith("/Catalogue"), "buyer sets a password and lands in their price book")
catalogue = buyer.get("/Catalogue")
check(re.search(r"Showing 1–24 of (\d{3}) products", catalogue) is not None, "price book lists the full range, 24 to a page")
check("Packing tape" in catalogue and "Boxes and cartons" in catalogue, "price book has sections")
check("£2.95" in buyer.get("/Catalogue/Product/KR-50-50"), "product page shows Acme's own Kraft price (£2.95)")
check("36 or more" in buyer.get("/Catalogue/Product/PT-48-66"), "product page shows Acme's bulk price break")
check("Linwood" in buyer.get("/Catalogue?category=packing-tape") and "KR-50-50" in buyer.get("/Catalogue?q=kraft"), "sections and search narrow the list")
check("expired or has already been used" in Session().get(form_page), "the invitation link cannot be used twice")

url, body = buyer.post("/Cart/Quick", "/Cart/Quick", [("sku", "PT-48-66"), ("qty", "36"), ("sku", "KR-50-50"), ("qty", "12"), ("sku", "NOPE-1"), ("qty", "3"), ("sku", ""), ("qty", "")])
check(b"2 lines added" in body and b"NOPE-1" in body and b"needs fixing" in body, "quick order adds 2 lines and keeps the unknown code in the grid")
check(buyer.get("/Cart/Quick?handler=Rows&count=5").count("<tr") == 5, "quick order can add more rows")
cart = buyer.get("/Cart")
check("£1.55" in cart, "36 rolls get the Trade quantity-break price (£1.55)")
check("£91.20" in cart and "£18.24" in cart and "£109.44" in cart, "order totals £91.20 + VAT £18.24 = £109.44")

url, body = buyer.post("/Cart?handler=Checkout", "/Cart",
                       {"PoReference": "SMOKE-PO-1", "DeliveryAddress": "Unit 4, Mill Lane\nBromley BR1 1AA", "Notes": "Smoke test"})
check("/Orders/Detail/" in url and b"Order sent" in body, "buyer sends the order and sees their customer copy")
reference = re.search(rb"SO-\d{6}", body).group(0).decode()
check("Order " + reference in latest_email(buyer_email)["Subject"], f"confirmation email for {reference} arrives")
check(reference in buyer.get("/Orders"), "the order is listed in the buyer's order history")

admin = staff.get("/Admin")
check(reference in admin and "Acme Packaging" in admin, "staff see the order in the back office")
token = TOKEN.search(admin).group(1)
with staff.opener.open(BASE + "/Admin?handler=Export", urllib.parse.urlencode({"__RequestVerificationToken": token}).encode()) as r:
    csv_text = r.read().decode()
check(reference in csv_text and "SMOKE-PO-1" in csv_text and "PT-48-66,36,1.5500" in csv_text, "export CSV contains the order lines for accounts")
check("Every order is in your accounts" in staff.get("/Admin"), "afterwards the back office shows nothing left to export")

brick = Session()
brick.post("/Account/Login", "/Account/Login", {"Email": "buyer@brick.test", "Password": "demo-password"})
brick.post("/Cart/Quick", "/Cart/Quick", [("sku", "KR-50-50"), ("qty", "40")])
check("over your available credit" in brick.get("/Cart"), "Brick & Co's order over its credit limit is blocked")
kraft = brick.get("/Catalogue/Product/KR-50-50")
check("£2.95" not in kraft and "£3.10" in kraft, "Brick sees its own Kraft price, never Acme's")
brick.post("/Cart?handler=Update", "/Cart", {"productId": re.search(r'name="productId" value="([0-9a-f-]+)"', brick.get("/Cart")).group(1), "quantity": "0"})

print("\nSmoke test passed.")
