# LoveB2B

A B2B trade ordering portal for wholesalers. Each client (a wholesaler) gets its own
deployment: one app container and one Postgres database, all running the same image.
Trade buyers order on account at their own prices; the wholesaler's staff run it from a back office.

**State:** a proof of concept, built in October 2026 and not in commercial use. The companies, products and prices are invented.

**Worth a look:** [`PriceLeakTests`](tests/LoveB2B.Tests/PriceLeak/PriceLeakTests.cs) signs in as two buyers and checks every
priced page for the other's prices; [`PriceResolver`](src/LoveB2B.Domain/Pricing/PriceResolver.cs) holds the pricing rules with no database or web
code; [DESIGN.md](DESIGN.md) explains the look ("the duplicate order book").

![Price book: the signed-in buyer's own prices, with stock, filters and search](docs/screenshots/price-book.png)

| Quick order: type or paste codes, priced as you go | Back office: orders, statuses and the export for accounts |
|---|---|
| ![Quick order grid with four product codes priced](docs/screenshots/quick-order.png) | ![Back office list of three orders with their statuses](docs/screenshots/back-office.png) |

## What the proof of concept does

| Who | Can |
|---|---|
| Buyer | Accept an emailed invitation and set a password; browse the **price book** (sections, brand and in-stock filters, search, sort by their own price, product pages with their bulk prices); type codes into the **quick order** grid (each row priced as they go, code suggestions, or paste from a spreadsheet); adjust the **basket** (quantity breaks apply); **send the order on account** with a PO number and delivery address, subject to the minimum order value and their credit limit; see order history and **order the same again**; get a confirmation email |
| Buyer without price permission (e.g. a picker) | Do all of that without ever seeing a price |
| Staff | Sign in to the **back office**; import products (with sections, brands, pack sizes, images and stock), price lists, customers (with credit limits and balances) and customer-specific prices from CSV with a checked preview; **invite buyers**; see and progress orders (Placed, Acknowledged, Dispatched, Cancelled); **download new orders as CSV** for the accounting system, each order exported once; see who changed what on the **activity** page |

Prices resolve per buyer: customer-specific price, then their price list (with quantity breaks), then the base price.
Orders keep a snapshot of each line's price.

## Stack

.NET 10, ASP.NET Core Razor Pages + htmx, EF Core, PostgreSQL 17, Docker Compose, Caddy, Mailpit (local email).

| Project | Holds |
|---|---|
| `src/LoveB2B.Domain` | Entities and pure rules, e.g. `PriceResolver` |
| `src/LoveB2B.Infrastructure` | EF Core `DbContext` and migrations; pricing, cart, checkout, orders, accounts, import, email |
| `src/LoveB2B.Web` | Razor Pages for buyers and the back office, `/health`, command-line verbs (`Commands.cs`) |
| `tests/LoveB2B.Tests` | Unit, service and HTTP tests, including the price-leak suite (needs Docker) |

## Ground rules

- **One codebase, one image.** Clients differ only in configuration, theme and data.
  No per-client branches; bespoke work goes in through extension points.
- **Client-private prices never leak.** Prices are resolved server-side for the signed-in
  buyer only, pages with prices are sent `Cache-Control: private, no-store`, and
  `PriceLeakTests` signs in as two buyers on every priced page. Any new page that shows
  a price must be added to `PriceLeakTests.PricedPages`.
- **Buyers and staff are separate.** Buyer pages need the Buyer role, `/Admin` needs the Staff role; tests check both ways.

## Develop

```bash
dotnet test                                   # 101 tests (starts Postgres containers)
dotnet ef migrations add <Name> -p src/LoveB2B.Infrastructure -s src/LoveB2B.Web -o Data/Migrations
```

## Client deployments

```bash
scripts/build.sh                              # build loveb2b:<git version>
scripts/new-client.sh acme "Acme Wholesale"   # provision; prints a back-office login once
scripts/new-client.sh demo "Demo Wholesale" --demo   # with demo data (see below)
scripts/clients.sh                            # list clients, versions, health
scripts/upgrade-all.sh                        # move every client to the newest image, one at a time
scripts/upgrade-client.sh <slug> <version>    # move or roll back one client
scripts/add-staff.sh <slug> <email>           # add a back-office user or reset a password
scripts/import.sh <slug> <kind> <file.csv> [--apply]   # same import as the back office, from the shell
scripts/export-orders.sh <slug> > orders.csv  # new orders for accounts (cron-friendly)
scripts/remove-client.sh <slug> [--delete-data]
python3 -I scripts/smoke-test.py              # end-to-end check against the demo client
```

Per-client settings and secrets live in `deploy/clients/<slug>/.env` (git-ignored, back them up):
`MIN_ORDER_VALUE`, `VAT_RATE`, `BRAND_COLOUR` (e.g. `#0B6E4F`), `SMTP_HOST`/`SMTP_PORT`/`EMAIL_FROM`.
Apply a change with `scripts/upgrade-client.sh <slug> <current version>`.

Locally the proxy listens on `127.0.0.1:8180` (each client at `http://<slug>.localhost:8180`) and
Mailpit shows every email at `http://127.0.0.1:8125`. 

### Demo client

`--demo` seeds a 135-line packaging wholesaler catalogue in 8 sections (`DemoCatalogue.cs`), a Trade price list
(10% off, plus a 36-roll break on packing tape), and two customers:
Acme Packaging (Trade prices, plenty of credit) and Brick & Co Removals (own prices, nearly at its credit limit).
Minimum order is £25. Password for all: `demo-password`.

| Sign in as | At |
|---|---|
| `buyer@acme.test`, `buyer@brick.test` | `/Account/Login` |
| `admin@demo.test` | `/Admin/Login` |

### Importing a client's data

In the back office (Import) or with `scripts/import.sh`. Order the first time: products, price lists, customers,
customer-specific prices. Formats and samples: `docs/import-samples/`. Headers match case-insensitively
("Base Price" or `base_price`). Rows are created or updated by key; records missing from a file are kept.
Any error blocks the whole file.

### Moving to a public host

Create `deploy/edge/.env` with `BASE_DOMAIN=example.com`, publish ports 80 and 443 in
`deploy/edge/compose.yaml`, point a wildcard DNS record at the host, and set each client's `SMTP_HOST` to a real
relay. Caddy then issues TLS per client subdomain. 

## Not in the proof of concept

Card payments (Stripe), Xero and Sage 50 connectors, public API and webhooks, rules builder, rep ordering, quotes,
multiple addresses per customer, password reset for buyers (staff can re-invite), tenant settings in the UI.

## How AI was used

Built with Claude Code, which wrote nearly all of the code. I decided what the product does, its rules and its trade-offs.
The history was private, so this repository starts from the finished proof of concept.

## Licence

MIT, see `LICENSE`.
