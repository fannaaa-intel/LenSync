# User manual: sections to update for Phase 8 (December 2026)

This lists what `docs/LENSYNC-User-Manual.docx` (version 1.0) needs after the panel revisions in
`docs/REVISIONS-2026-12.md`. The manual itself has not been rewritten yet.
Screenshots: the regression run saves usable captures in `tests\LenSync.Regression\out` (file names below).
Every figure needs a new capture, because the type is larger now (item 18).

## New text

| Section | What changes | Items |
|---|---|---|
| Cover table / Revision history (T1, T2) | Version 1.1, December 2026: "Panel revisions: billing-only bookings, E-Payment, walk-in bill, admin code, larger text." | all |
| 1.2 Scope | LENSYNC bills **approved** bookings that come from the studio's booking system. It doesn't create, schedule or cancel bookings. Payment methods: Cash or E-Payment (GCash / Maya). | 1, 9 |
| 1.3 Table 1 (roles) | Cashier: "Records downpayments, bills approved bookings and walk-ins, issues receipts" (no longer records bookings). | 1-4 |
| 1.5 Overview + Table 3 (statuses) | Rewrite. The booking system approves a booking, then LENSYNC records the downpayment (optional), bills it, takes payment and prints the receipt. Statuses shown: **Needs downpayment**, **Downpaid**, **Fully paid**, **Voided**, **Cancelled**. Pending and Unpaid are gone. New sequence: Bill now → Complete payment → Print receipt. | 1, 7 |
| 4, Table 7 note | Keep/discard questions: **Keep editing** is the highlighted default (Enter keeps). | 19 |
| 5 Dashboard, Table 8 | Replace "Awaiting payment" with **Balance**: pesos still owed on approved bookings (package price − downpayment), plus "n bookings". Click it to open Add Service > Bookings. | 13 |
| 6 intro | The three tabs stay, but Bookings is now a list of approved bookings, not a booking form. | 1-2 |
| 6.1 Bookings | Filters: Open · Fully paid · Voided · Cancelled · All. Columns include **Paid via** (e.g. "GCash · Ref 1234"). Actions: **Bill now**, **Record downpayment**, **History**. | 2, 6, 7 |
| 6.1.1–6.1.4 | **Delete** Recording / Editing / Shoot done / Cancelling a booking, and Table 9 (booking fields). | 2 |
| new 6.1.1 Recording a downpayment | Select an Open booking with no downpayment, then click Record downpayment. Enter the amount (up to the package price), choose Cash or E-Payment, and for E-Payment pick GCash/Maya and enter the reference no. Save, then confirm. One downpayment per booking. | 4, 9 |
| new 6.1.2 Booking history | Click **History** or the status pill. A read-only timeline shows received, downpayment, final payment (or voided/cancelled with reason), each with date, time and staff. | 8 |
| 6.2 Billing intro | Lists approved bookings (Needs downpayment / Downpaid), not "Unpaid". | 1 |
| new 6.2.x Walk-in bill | Billing tab > **Walk-in bill**: customer name, contact no., package → **Continue to bill**. The bill opens right away. If you close it without paying, the walk-in stays in the list. | 3 |
| 6.2.1 Billing | Title "Billing a booking". The header shows the **booking number** in large type, with the customer under it. Remove the add-on step. **Other item...** suggests extras used before (↓ / F4 or the "n used before" hint), and picking one fills the price. Paid via = **Cash \| E-Payment**; E-Payment shows GCash / Maya plus the required reference no. Describe the **Terms of payment** block (downpayment and balance). | 5, 9, 10, 11 |
| 6.2.3 IMPORTANT note | "package and add-on prices" → "package prices". | 11 |
| 6.2.4 Printing the receipt | The receipt prints the package's **inclusions** under the package line, and a **Terms of payment** block. Paid via reads "E-Payment (GCash) · Ref …". The receipt is only as tall as its content (at most half letter). | 10, 12 |
| 7.1 steps 3–4 | Click **Print report** to open the large **Print preview** window (Page n of N, Previous/Next, mouse wheel turns pages). Click **Print report** there to choose the printer. **Close** prints nothing and issues no number. | 14 |
| 7.1 (signature line) | The signatures (Prepared by / Owner's signature) come right after the last table, and move to a new page only if they don't fit. The owner's signature scales to its line. | 16 |
| 7.1.1 Adjusting the preview | Remove the "−, Fit width, +" controls. Zoom with **Ctrl + mouse wheel** or Ctrl+Plus/Minus/0 (hint "Ctrl + scroll to zoom" in the corner). Drag or Shift+wheel to move when zoomed in. | 15 |
| Table 11 (report types) | Sales by package: "each package, and **Other items**" (no add-ons). Sales by payment method: E-Payment (GCash / Maya). | 9, 11 |
| 8 intro | Five tabs: Users, Roles & access, Packages, Studio, Email (no Add-ons). | 11 |
| 8.1.1 Creating a user account | New step: when the role is **Admin** (or an existing user is changed to Admin), LENSYNC emails a 6-digit code to the logged-in administrator. Enter it to confirm (10 minutes, 5 tries, works once, **Send a new code**). If email can't be sent, enter **your password** instead. A note under Role says this before you save. | 17 |
| Table 12 (user actions) | Edit: changing a role to Admin asks for the code (as in 8.1.1). | 17 |
| 8.3 Packages | Add: the inclusions print on the receipt under the package (2 lines at most). | 12 |
| 8.4 Add-ons | **Delete** the section. Mention in 6.2.1 that extras are entered with Other item. | 11 |
| 8.6 Email | Email is also used for the **admin approval code** (8.1.1), not only password reset. | 17 |
| 9 Troubleshooting, Table 14 | "A package or add-on is not listed" → "A package is not listed". Add: "The admin code email doesn't arrive" → check Spam, click Send a new code, or use your password when LENSYNC offers it. Add: "A booking isn't in the list" → only approved bookings appear; pending ones stay in the booking system. | 1, 11, 17 |
| Appendix A Glossary | Remove **Add-on**. Booking: "a shoot approved in the booking system, or a walk-in". Add **E-Payment**, **Walk-in**, **Balance (dashboard)**, **Terms of payment**, **Admin approval code**. | 1, 3, 9, 13, 17 |
| Appendix B, Table 19 | Booking BK-…: "issued by the booking system, or when a walk-in bill is started". | 1, 3 |

## New or replaced screenshots

| Figure | Capture |
|---|---|
| Fig. 1 Log-in screen | retake (larger type) |
| Fig. 2 Main window / Dashboard (Balance tile) | `ui-dashboard-daily.png` |
| Fig. 3 Add Service > Bookings (new list, Paid via, actions) | `ui-bookings-open.png` |
| new: Record downpayment (E-Payment + ref) | `ui-downpayment-dialog.png` |
| new: Booking history timeline | `ui-history-dialog.png` |
| new: Walk-in bill form | `ui-walkin-dialog.png` |
| Fig. 4 Billing window (booking no. heading, Cash \| E-Payment, Terms of payment) | `ui-billing-dialog.png` |
| new: Other item with suggestions | take by hand (Billing > Other item..., press ↓) |
| Fig. 5 Receipt preview (inclusions, Terms of payment) | `ui-receipt-dialog.png` |
| Fig. 6 Reports > Create report (zoom hint, no pill) | `ui-reports-create.png` |
| new: Print preview window | `ui-report-preview.png` |
| new: New user with Admin role + approval card | `ui-user-dialog-admin.png`, `ui-admin-code-dialog.png` (the email-code version: take by hand with Gmail set up) |
| Fig. 7 Settings > Studio | `ui-settings-studio.png` |
| new (optional): Keep editing / Discard confirm | `ui-confirm-discard.png` |

## Navy, white and gold theme (2026-12-14)

Every screen changed color (same layout, same steps), so **all screenshots in the manual must be retaken**. Where the text
mentions a "black" button or sidebar, say "gold" (main button) and "navy" (sidebar). Printed receipts and reports did not change.
