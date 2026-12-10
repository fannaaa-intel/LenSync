# LENSYNC — Panel revisions (December 2026)

Save this file in the repo as `docs/REVISIONS-2026-12.md`. The phase prompts point Claude Code here, so the
decisions are read once and not re-explained.

---

## The spec (decisions already made)

**Direction:** LENSYNC is a **billing-only** system (the accounting side): bill approved bookings, take payments,
issue receipts, track balances, print reports. It does **not** create, schedule or cancel bookings any more. A
separate booking system does that and will be integrated in the **next phase** of the project (not now).

### Bookings coming in
1. **Approved bookings only.** Add booking status `Approved` (= ready to bill; replaces `Unpaid`). Bookings with
   status `Pending` belong to the booking system and are never shown in LENSYNC. Migrate existing `Unpaid` rows to
   `Approved`. Flow becomes: `Pending` (booking system) → `Approved` → `Paid`; `Approved` → `Voided` (Billing, reason
   required); `Cancelled` stays readable for old rows. For this phase, approved bookings arrive through the shared
   `bookings` table; seed.sql gets realistic sample `Approved` bookings (some with, some without a downpayment).
2. **Remove from the Bookings tab:** New booking, Edit, Cancel booking and Shoot done. Booking details are owned by
   the booking system. Keep: search, filters, **Bill now**, plus the new actions below.
3. **Walk-in bill** (new, in the Billing tab): button "Walk-in bill" → small form (customer name, contact no.,
   package) → creates an `Approved` booking with `source = 'Walk-in'` and opens the bill right away. Add
   `bookings.source VARCHAR(20) NOT NULL DEFAULT 'Booking system'` (CHECK: 'Booking system' / 'Walk-in').
4. **Record downpayment** (new, Bookings tab): on an `Approved` booking with no downpayment → amount, method,
   reference no. (e-payment) → saved in one DB transaction with an audit entry. This is a payment, so it belongs in
   billing. Can't exceed the package price.
5. **Bigger booking ID:** in the Billing dialog header the booking number (e.g. `BK-2026-0001`) is the large heading;
   customer name moves to the line under it.
6. **"Paid via" column** in the Bookings list, between Downpaid and Status: `GCash · Ref 1234`, `Cash`, or `—`.
7. **Payment-based status** (display text, derived; DB values stay as in item 1):
   - `Approved` + no downpayment → **Needs downpayment**
   - `Approved` + downpayment → **Downpaid**
   - `Paid` → **Fully paid**
   - `Cancelled` / `Voided` → same words as now
   Filters become: Open (Needs downpayment + Downpaid) · Fully paid · Voided · Cancelled · All.
8. **Status history:** clicking a booking's status pill (or a "History" button) opens a read-only timeline card built
   from data that already exists (`bookings`, `transactions`, `audit_logs`): approved/received (date) → downpayment
   (amount, method, ref, date, by whom) → final payment (amount, method, receipt no., cashier) → or voided/cancelled
   with reason. Each step shows date/time and staff name.

### Billing and payment
9. **E-Payment:** the method choice becomes **Cash | E-Payment**. Choosing E-Payment shows a provider choice
   (GCash / Maya) and the reference no. (required). Stored values stay `Cash`/`GCash`/`Maya` — no data migration.
   Same in Record downpayment. Receipts/reports show e.g. "E-Payment (GCash) · Ref 1234".
10. **Terms of payment:** the Billing dialog and the receipt show a small "Terms of payment" block: downpayment
    (amount, method, ref, date) and balance (amount, method, ref).
11. **Remove the Add-ons feature:** remove Settings > Add-ons tab and the add-on picker in the Billing dialog. All
    extras are entered with **Other item…**. In Other item, the description box suggests items used before (distinct
    past `Other` descriptions with their last price; picking one fills the price, still editable). Reports: drop the
    Add-ons section; extras show under "Other items". Do **not** drop the `addons` table or old `Addon` lines — old
    receipts and reports must still display and add up.

### Receipt
12. **Item description:** under the package line, print the package's inclusions (small, slate, wrapped, max 2
    lines, ellipsis if longer). The receipt must stay within half letter.

### Dashboard
13. **"Balance" tile** replaces "Awaiting payment": peso total still owed on `Approved` bookings
    (package price − downpayment), note = "n bookings". Clicking it opens Add Service > Bookings (Open).

### Reports
14. **Full preview before printing:** "Print report" opens a large preview window (all pages, page n of N, scroll)
    with Print / Close, like the receipt preview; printing starts from there.
15. **Remove the zoom pill** ("− Fit width +") from `PagePreview`. Zoom stays on Ctrl+scroll and Ctrl+Plus/Minus/0;
    show a faint hint "Ctrl + scroll to zoom" in a corner.
16. **Signatures auto-adjust:** the signature block follows right after the last table (not pinned to the page
    bottom); a new page only if it doesn't fit. Signature images scale to fit their line keeping aspect ratio,
    whatever size they were drawn. Two signers stay: "Prepared by" and "Owner's signature".

### Security
17. **Gmail code before adding an admin:** creating an Admin account, or changing a user's role to Admin, first sends
    a 6-digit code to the logged-in admin's registered Gmail (existing SMTP settings). Same rules as forgot password:
    stored hashed, 10-minute expiry, max 5 attempts, single use, audit logged. If sending fails (offline / SMTP not
    set), fall back to asking for the current admin's password (BCrypt check). Enforce in `UserAdmin`, not only in UI.

### Look and usability
18. **Bigger fonts and titles:** raise sizes in `Theme.vb` only (one place): module title, page title, tab labels,
    section headers clearly larger; body and labels one step larger. Everything must still fit at 1366×768 and at
    150% DPI (run the layout sweep).
19. **Keep before Discard:** in every keep/discard-style confirm, the safe option is the primary, first, focused
    button (e.g. "Keep editing" / "Discard"). Check `LsDialog.Confirm` return values so the logic still matches.

### Next phase (not now)
- Full booking-system integration (approving bookings, receiving them automatically).

---

## How to run it with minimal usage

- Run **one phase per session**. Type `/clear` before each phase.
- Each prompt tells Claude Code exactly which files to open, so it doesn't re-explore the repo.
- Every phase ends with: build clean (0 errors/warnings), commit. The full regression only runs in the last phase.
- If a phase stops halfway, start a new session with: *"Continue Phase X from docs/REVISIONS-2026-12.md. Check
  `git status` and `git log -3` first."*
