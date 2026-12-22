# LoveB2B design: "the duplicate order book"

Decided 2026-10-11 with the distinctive-frontend-design skill. Tokens live in `src/LoveB2B.Web/wwwroot/css/site.css` (`:root`).

## Subject
- **Who:** trade buyers at small firms (packaging, removals, builders) re-ordering consumables, and the wholesaler's office staff.
- **Their worry:** "is this my price, have I got the codes right, will it arrive".
- **Primary job:** send a repeat order fast, at my price.
- **Real content:** SKUs, quantities, prices, order references, delivery addresses. No photography.
- **Givens:** each deployment is the *wholesaler's* portal, so the client's name leads in the app bar and LoveB2B is only a footer credit. Clients can set `BRAND_COLOUR` (the stripe above the app bar).

## Concept
Trade ordering's own printed matter: the NCR duplicate order book. The quick-order pad is the ruled **yellow copy**
you fill in; a placed order becomes the **pink customer copy** with a perforated top edge and its real order number
printed top-right in red, as on a pre-numbered docket. Everything else is plain and quiet.

Visual reference: carbonless duplicate order books (e.g. Silvine or Tower "Duplicate Order Book", white/yellow/pink sheets, red docket numbers).

## Tokens
| Role | Hex |
|---|---|
| Page (the counter) | `#E9EDF1` |
| Sheets | `#FFFFFF` |
| Carbon ink: text, primary buttons | `#1F2B4D` |
| Secondary text | `#55607A` |
| Order-pad yellow / its ruling | `#FFF1A8` / `#E8D36B` |
| Customer-copy pink | `#F9D3DC` |
| Docket number red | `#9B1235` |
| Dispatched green | `#D3EEDB` |
| Errors | `#A3122F` |

Status pills use the copy colours: Placed = pink, Acknowledged = yellow, Dispatched = green, Cancelled = struck-through grey.

## Type
- **Barlow Condensed 600** for headings (36-76px), from warehouse signage and stock labels.
- **Atkinson Hyperlegible Next** for text (17px / 1.55), and **Atkinson Hyperlegible Mono** for SKUs, quantities and money.
  Chosen because misreading 0/O and 1/l/I in a product code is a real ordering error; these faces are designed against that.

## Key screens
```
Quick order (desktop)                         Customer copy
+--------------------------------------+    +~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~+  +-----------+
| Client name        Price book  Pad 3 |    |                 No. SO-000004|  | Sent      |
+--------------------------------------+    | Customer copy                |  | Your PO   |
| Order pad                            |    | (Placed)                     |  | Deliver to|
| +~~~~~~~~~~~~~~~+ +-----------------+|    | Product        Qty Each Total|  | [Order the|
| | ruled yellow  | | line  product   ||    | ...                          |  |  same     |
| | PT-48-66, 36  | | 1 PT-48-66 £1.55||    | Goods / VAT / On account     |  |  again]   |
| | KR-50-50, 12  | | 2 KR-50-50 £2.95||    +------------------------------+  +-----------+
| | [Add lines]   | | 3 NOPE-1: error ||
| +~~~~~~~~~~~~~~~+ +-----------------+|    Phone: one column; customer copy hides the
| Your order: table  |  Send the order |    "Each" column; price book rows become
+--------------------------------------+    name/code left, price right, quantity below.
```

## The one bold thing
The pink customer copy of a sent order: perforated edge and red docket number. Everyday screens (price book,
quick order, basket) are deliberately plain: white sheets, aligned columns, nothing to get in the way of typing codes.

## Rejected, and why
- **Ruled yellow "order pad" textarea** (red margin line, torn edge) as the quick-order control: the client found it
  strange, and a single free-text box gave no per-line feedback. Replaced 2026-10-11 by a plain code/quantity grid
  that prices each row as you leave it, with paste-from-spreadsheet tucked behind a disclosure.
- **First pass "trade counter ledger"** (cream `#F6F3EC`, Archivo + Instrument Serif + IBM Plex Mono, rose accent, numbered
  index rows, uppercase mono labels): it was the generic AI look the design log warns about, and repeated three other projects.
- **"Yellow copy" label on the pad:** decoration and jargon; removed in the critique pass.
- **Numbered catalogue rows (01, 02):** not a real sequence; the order number is the only number shown as a "printed" number.

## Checked
Screenshots at 390px and 1366px for every screen (welcome, price book, order pad, orders, customer copy, back-office
orders, order, customers, import). No sideways scroll at 390px. Reduced motion turns off the only animation (pad preview ink-in).
