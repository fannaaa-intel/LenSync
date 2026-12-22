# LENSYNC — Billing and Payment System for Photography Studios in Aparri

Capstone/thesis project (BS Accounting Information System, Cagayan State University – Aparri).
Desktop billing & payment system for a photography studio: bookings → billing → payment → invoice → reports.
It will be evaluated by IT experts using **ISO/IEC 25010** (functionality, performance, compatibility,
usability, reliability, **security**, maintainability, portability) and by owners/staff using **UTAUT2**.
Quality, security and ease of use matter as much as features.

---

## Tech stack (do not change without asking)

- **Language/UI:** VB.NET, Windows Forms, **.NET Framework 4.8**, Visual Studio 2022
- **Database:** MySQL/MariaDB via **XAMPP**, database name **`lensync_db`** (utf8mb4 / utf8mb4_unicode_ci)
- **NuGet packages:** `MySql.Data` (DB), `BCrypt.Net-Next` (password hashing). Ask before adding any other package.
- **Charts:** `System.Windows.Forms.DataVisualization` (built into .NET Framework 4.8)
- **Printing:** `System.Drawing.Printing.PrintDocument` (custom drawn), `PrintPreviewDialog`
- **Email:** `System.Net.Mail.SmtpClient` (Gmail SMTP + App Password, settings stored in `settings` table)
- Timezone/currency: Asia/Manila, Philippine Peso (₱), format `₱#,##0.00`

## Build

- Build from the command line after every change and fix all errors/warnings before handing back:
  - Find MSBuild: `"C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe" -latest -find MSBuild\**\Bin\MSBuild.exe`
  - Build: `MSBuild.exe LenSync.sln /p:Configuration=Debug /v:minimal`
- Restore NuGet packages with `MSBuild.exe LenSync.sln /t:Restore` (or `nuget restore`) when packages change.
- Claude cannot see the screen. After UI work, tell the user exactly what to click/check in the running app.
- This PC: repo is `C:\Users\DELL\source\repos\LenSync` (own git repo, branch `main`; the home folder is a different repo).
  `git` is not on PATH — use VS's bundled one:
  `"C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe"`.
- Packages: `MySql.Data 8.4.0`, `BCrypt.Net-Next 4.2.0` (SDK-style `LenSync.vbproj`, `net48`).
- This PC also has a `MySQL80` Windows service (start type Automatic, root has a password). When it runs it holds port
  3306, XAMPP's MariaDB can't start, and LENSYNC can't log in to the DB. Ask the user; don't stop services yourself.
- Test harness (C# net48 console referencing LenSync.exe, App.config -> throwaway `lensync_test`): run UI scripts inside
  `Application.Run` and wait with `await Task.Delay`. `Application.DoEvents` loops lose the WinForms sync context, so code
  after `Await` resumes on the thread pool and animation timers started there never tick (a false "stuck animation").
- Rebuild DB: `C:\xampp\mysql\bin\mysql.exe -u root --default-character-set=utf8mb4 -e "source database/full_install/2026-12-11/schema.sql"` then the same with `seed.sql`.
- DB change = new `database/migrations/<today>/NNN_name.sql` + same change in schema/seed, rename the `full_install` date folder, update
  `database/README.md` (version, list, check query).
- DPI: app is system-DPI aware (`app.manifest`); forms are built in code with `AutoScaleMode.None`, so wrap every
  code-set pixel size in `Theme.Dpi()`. Fonts are in points and scale on their own. Client PCs may run at 150%.
- UI API in place: `LsDialog`, `Toast`, `Validator` (`UI\Dialogs`), `LsButton` (`UI\Controls`, `Kind` = Primary/Secondary/Ghost),
  `Gfx` (rounded rects, viewfinder brackets, lens icons), `Tween`/`Easing` (`UI\Motion.vb`). Errors: `AppLog.Write(ex, context)`,
  user text from `Db.FriendlyMessage(ex)`. Validator: leave ~22px (96-dpi) under each field for the message line.
- Popups with fields: subclass `UI\Dialogs\LsFormDialog` (put controls in `Body`, implement `OnSubmitAsync`, show with
  `ShowCard(owner)`); all popups derive from `CardWindow`. Inputs: `LsTextBox` (set `FieldName` = label text for
  accessibility), `InlineNotice` for form-level messages, `PasswordChecklist` for new passwords.
- Run DB work off the UI thread with `Await Task.Run(...)` inside Async handlers; the forms run under ShowDialog /
  Application.Run, so continuations return to the UI thread.
- Gotcha: when an `Application.Run` loop ends, WinForms drops the thread's ThreadException handler and its
  WindowsFormsSynchronizationContext — `Program.PrepareUiThread()` re-attaches both before every screen. Keep it.
- Gotcha: VB runs a subclass's field initializers AFTER the base constructor, so a base class must not call
  overridable layout/paint code from its constructor (ModulePage.OnLayout waits for IsHandleCreated).
- Tabbed modules: subclass `Modules\TabbedView` (tab names + `CreatePage`); each tab is a `Modules\ModulePage`
  (title/description header, `AddAction`, `LayoutToolbar`, `RunAsync`; override `RefreshOnShow` to reload on every visit).
- Pickers: `LsSelect` (drop-down, optional right-aligned detail like a price), `LsDatePicker` (month calendar); both derive
  from `FieldShell` and open a `PopupHost` (ToolStripDropDown). Never use ComboBox/DateTimePicker. `LsGrid.SolidStatuses`
  picks which status pill is solid per list.
- In VB, `Dir`, `When` and `Now` are reserved/built-in names: don't use them as variable names.
- Receipts: `Printing\InvoicePrinter.Render` draws in points (`PageUnit = Point`); the same drawing feeds the on-screen
  preview (`RenderPreview`, draw it with an explicit pixel size, never DrawImageUnscaled) and the printer.
- Data changes that the Dashboard must see raise `AppEvents.RaiseSalesChanged()` (Phase 5 subscribes).
- Module views with unsaved edits implement `Modules.IGuardedView` (MainForm asks before switching/logging out).
- Session ends in Program after the shell is disposed; UI code that may outlive it uses `Session.CurrentUserId` (0 = none).
- Custom title bar (2026-12-10): `MainForm` inherits `UI\BorderlessWindow` (no Windows frame; snap/taskbar styles,
  maximize = monitor working area via WM_GETMINMAXINFO, 6px resize band incl. an IMessageFilter over child controls,
  Win11 corners, "Are you sure you want to exit?" in OnFormClosing unless `IsLogoutClose`). Window buttons =
  `UI\Controls\WindowButtons` at the right end of MainForm's header; header + sidebar brand row call `CaptionMouseDown`.
  All Win32 lives in `UI\Native.vb`. The close-hover red (`Theme.CloseHover/ClosePressed`) is the one agreed hue.
  LoginForm is a BorderlessWindow too: opens maximized (restore = 1100x700 centered, min 900x600; `ConfirmOnExit` = False),
  its top bar drags it, `WindowButtons.OnDark` = light glyphs on navy. Regression closes MainForm with
  `bot.Expect(... "Exit LENSYNC" ...)`. DrawToBitmap draws overlapping siblings in the wrong z-order (the login's
  window buttons vanish in it): capture such screens with PrintWindow.

---

## Folder structure

```
C:\Projects\LenSync\
  CLAUDE.md
  LenSync.sln
  database\
    README.md           -- START HERE: latest version, what to import on a new / existing laptop, version check
    full_install\<date>\ -- schema.sql + seed.sql for a NEW laptop (only one date folder is kept; ERASES lensync_db)
    migrations\<date>\   -- NNN_name.sql for a laptop that already has data (keeps it); numbers run across folders
  docs\                 -- test cases, user manual, notes
  src\LenSync\
    App.config          -- connection string ONLY here (portability)
    Core\               -- Db.vb, Session.vb, Security.vb, Permissions.vb, AuditLog.vb, AppSettings.vb
    Data\               -- one repository per module: UserRepository.vb, BookingRepository.vb, ...
    Models\             -- plain classes: User.vb, Booking.vb, Transaction.vb, ...
    UI\
      Theme.vb          -- ALL colors, fonts, sizes live here
      Dialogs\          -- LsDialog.vb, Toast.vb, Validator.vb
      Controls\         -- reusable themed controls (LsButton, LsTextBox, StatTile, SidebarButton...)
    Forms\              -- LoginForm, ForgotPasswordForm, MainForm (shell)
    Modules\            -- UserControls loaded inside MainForm: DashboardView,
                           AddServiceView (incl. bookings), ReportsView, SettingsView, VerifyReportView
                           (ModulePage/TabbedView bases; Settings\*Page and AddService\*Page are their tabs)
    Printing\           -- InvoicePrinter.vb, ReportPrinter.vb
```

**Shell pattern:** `MainForm` = left sidebar + content panel. Each module is a `UserControl` swapped into
the content panel (with a short fade/slide). No separate windows for modules; dialogs only for popups.

---

## Business decisions (agreed defaults)

1. **Bookings — LENSYNC is billing-only (2026-12):** bookings are created, scheduled and cancelled by a separate
   booking system that writes to the shared `bookings` table (full integration = next phase). LENSYNC never creates,
   edits or cancels a booking; the Add Service > Bookings tab only lists, searches, records a downpayment, shows
   History and starts a bill. Statuses (DB): `Pending` (booking system; never shown or billable in LENSYNC) →
   `Approved` (ready to bill; replaced `Unpaid`) → `Paid`; `Approved` → `Voided` (bill voided in Billing before payment,
   reason required, VOID_SALE); `Cancelled` = old/booking-system rows, read-only. Reason/by/at live in
   `bookings.closed_reason/closed_by/closed_at`. On screen the status is payment-based (`Booking.DisplayStatus`):
   Needs downpayment / Downpaid / Fully paid / Voided / Cancelled; filters Open · Fully paid · Voided · Cancelled · All.
   `bookings.source` = `Booking system` (default) or `Walk-in` (Billing > "Walk-in bill": name, contact, package →
   Approved booking, bill opens right away). Billing works only on `Approved` bookings. Keep `bookings` generic.
2. **Standalone system, integration-ready:** own users/roles; access is controlled per **module permission**.
3. **One studio per installation.** Business name, address, contact, logo, owner signature live in `settings`.
   No `studio_id` columns.
4. **Pricing:** admin maintains **packages** (name, inclusions, price) in Settings > Packages; the receipt prints the
   package's inclusions under its line (max 2 lines). Extras are **Other** lines (Other item...) with a manual
   description and price; the description suggests past extras (completed Other + old Addon lines, last price,
   still editable). **Add-ons were removed 2026-12:** no Settings tab, no picker, new bills refuse `Addon` lines; the
   `addons` table and old `Addon` lines stay so old receipts and reports still display and add up (reports show them
   under "Other items").
   **Discount:** fixed amount or percent, reason required, written to audit log.
5. **Downpayment** is recorded on the booking. Add Service bills the **full remaining balance** (no installments).
   `Tax = (Σ items − discount) × tax rate` (rounded to the centavo); `Total = Σ items − discount + tax`;
   `Balance due = Total − downpayment`; `Change = Tendered − Balance due`. Tax rate: `settings.tax_rate` (percent,
   default 6, 0 = no tax line), edited in Settings > Studio; stored per sale in `transactions.tax_rate/tax_amount`.
6. **Payment methods:** stored `Cash`, `GCash`, `Maya` (no data migration); on screen **Cash | E-Payment** — choosing
   E-Payment shows the provider (GCash / Maya) and a required **reference number**, both on the bill and in Record
   downpayment. Shown as "E-Payment (GCash) · Ref 1234" (`PaymentMethods.Label/Describe`); narrow columns show the
   provider only. No API integration (the thesis delimitation excludes online banking/credit-card integration). For
   e-wallets, tendered = balance, change = 0. A downpayment (one per booking, ≤ package price) is recorded in Add
   Service > Bookings (`BookingAdmin.RecordDownpayment`, audit DOWNPAYMENT) with `bookings.downpayment_at` (older rows
   fall back to created_at). Bill dialog and receipt show a "Terms of payment" block (downpayment + balance).
7. **Printing:** regular printer, short bond. Invoice = one receipt per page, 5.5" wide and only as tall as its content
   (≤ half letter; `InvoicePrinter.PageHeightFor`); reports = letter (8.5" × 11").
   User picks the printer via PrintDialog; the printer name is recorded.
   Invoice title: **"ACKNOWLEDGMENT RECEIPT"** with footer "This document is not valid as a BIR invoice."
   (the system is not BIR-registered).
8. **Roles** (permissions editable by Admin via checkboxes):
   - `Admin` — all modules
   - `Cashier` — Dashboard, Add Service
   - `Accounting` — Dashboard, Reports
   Modules (permission keys): `DASHBOARD`, `ADD_SERVICE` (bookings + billing), `REPORTS`, `SETTINGS`, `VOID_SALE`.
   (`BOOKINGS` was removed on 2026-11-10 when bookings moved into Add Service.)
9. **Forgot password:** username + registered email → 6-digit code emailed → verify → set new password.
   If offline, Admin resets the password in Settings.

---

## Database conventions

- Table/column names: **lowercase_snake_case**. Primary key `id INT AUTO_INCREMENT`. Engine InnoDB.
- Every table: `created_at DATETIME DEFAULT CURRENT_TIMESTAMP`; mutable tables also `updated_at`.
- Money: `DECIMAL(12,2)` in MySQL, **`Decimal`** in VB. Never `Double`/`Single` for money.
- Soft delete / deactivate (`is_active`), never hard-delete users, packages, bookings or transactions.
- Document numbers (generated in a DB transaction, unique index):
  `BK-2026-0001` (booking), `AR-2026-000001` (receipt/transaction), `RPT-2026-0001` (report).

### Tables (initial design)

| Table | Key columns |
|---|---|
| `roles` | id, name, description |
| `permissions` | id, perm_key, label |
| `role_permissions` | role_id, permission_id |
| `users` | id, username (unique), password_hash, full_name, email, role_id, is_active, failed_attempts, locked_until, last_login |
| `password_resets` | id, user_id, code_hash, expires_at, attempts, used_at |
| `packages` | id, name, inclusions, price, is_active |
| `addons` | id, name, price, is_active |
| `bookings` | id, booking_no, customer_name, contact_no, customer_email, package_id, schedule_at, downpayment, downpayment_method, downpayment_ref, status, notes, created_by |
| `transactions` | id, receipt_no, booking_id, subtotal, discount_type, discount_value, discount_amount, discount_reason, total, downpayment, balance_due, payment_method, reference_no, amount_tendered, change_amount, status (`Completed`/`Voided`), void_reason, voided_by, voided_at, cashier_id, printed_count |
| `transaction_items` | id, transaction_id, item_type (`Package`/`Addon`/`Other`), ref_id, description, qty, unit_price, line_total |
| `report_logs` | id, report_no, report_type, date_from, date_to, filters_json, row_count, total_amount, content_hash, verification_code, generated_by, printer_name, generated_at |
| `audit_logs` | id, user_id, action, entity, entity_id, details, created_at |
| `settings` | setting_key (PK), setting_value — business_name, address, contact, logo_path, signature_path, smtp_*, report_secret |
| `doc_sequences` | doc_type, seq_year (PK together), last_no — counters for BK/AR/RPT; use `Db.NextDocumentNo(conn, tx, prefix, digits)` inside the save transaction |

Added in Phase 1 beyond the initial design: `users.must_change_password` (seed admin = 1), `bookings.is_active` (soft delete),
CHECK constraints on statuses/methods/amounts. Status/method columns are `VARCHAR` + `CHECK` (not ENUM) to stay integration-friendly.

---

## Security rules (ISO 25010 security is graded)

- **Always parameterized queries** (`MySqlCommand.Parameters.AddWithValue`). Never concatenate user input into SQL.
- Passwords: **BCrypt** hash only. Never store, log, or display plain passwords.
- Login: generic error "Invalid username or password." Lock account 5 minutes after **5 failed attempts**.
- Reset codes: 6 digits, stored **hashed**, expire in **10 minutes**, max **5** attempts, single use.
- Every module checks `Session.HasPermission(key)`; sidebar hides modules the user can't access.
  Check permission again inside the action (not only in the UI).
- Audit log: login/logout, failed login, account create/edit/deactivate, password reset, discount, void, report print.
- Saving a sale = **one DB transaction** (transaction + items + booking status + audit). Roll back on any error.
- Report record: `content_hash` = SHA-256 of the report data; `verification_code` = first 10 chars (Base32)
  of HMAC-SHA256(content_hash + report_no, `report_secret`), stored in report_logs only. The Verify tab and the
  printed code were REMOVED on 2026-11-24 (panel revision); printouts show the report no. only.
- Catch exceptions at UI boundaries, show a friendly LsDialog, write details to a log file in `%AppData%\LenSync\logs`.

---

## UI / Theme rules: navy, white and gold

Since 2026-12-14 (user request) LENSYNC shares one look with the other two LenSync systems: `..\lensync-studio-sms`
(`Kit\Theme.vb`, same token names and values) and `..\LenSyncAccounting` (`UiTheme.vb`, slightly darker navy/gold). Read those
for their look only; never edit them from here.

- Tokens in `UI\Theme.vb` (names are roles): `Ink #102A4C` (navy: headings, sidebar, selected segment/check, solid pill) ·
  `Charcoal #243B5E` (body text) · `Slate #5A6B85` (secondary text) · `Silver #97A6BB` (borders/disabled) · `Mist #E1E7EF`
  (dividers) · `Snow #F4F7FB` (page bg, table header) · `White` (cards) · `InkDeep/InkLift/InkLine/OnInkMuted` (on navy).
- **Gold = focus:** primary button (gold fill, navy text), active sidebar item/tab, selected row bar, focused input halo, today's
  bar in the chart, dialog brackets. Never a status, never plain `Gold` text on white: use `GoldText #8A6A12` for words,
  `GoldDeep` for lines, `GoldWash` for notices and the "Balance" tile. No other hues (one exception: the close button's red).
- Shared drawing: `Gfx.InkBrush` (navy gradient; fill BEFORE turning on anti-aliasing or the edges go see-through),
  `Gfx.DrawGlow`, `Gfx.DrawGlass`, `Gfx.DrawField` (every input box), `Brand.DrawBadge` (logo on navy),
  `StatTile.Surface` = Plain / Navy / Gold.
- **Paper stays black and gray:** `Printing\*` and the signature pen use `Theme.Print.Ink/Slate/Silver/Mist`, not the screen
  tokens (small text must stay sharp on black-only printers).
- Font: **Segoe UI** (body 11pt, labels 10pt, titles Segoe UI Semibold 18–24pt). One typeface only.
- Flat controls, generous padding, rounded corners (`RadiusSmall` 10 inputs/buttons, `Radius` 14 cards) drawn with GDI+, subtle shadows on cards/dialogs.
- Meaning must never depend on color: use icons, weight, text and motion.
- Never hard-code a color or font outside `Theme.vb`.
- Keyboard friendly: logical TabIndex, Enter = primary action (with confirm for money actions), Esc = cancel/close.

### Dialogs, toasts, validation — dynamic, never static

- **Never use `MessageBox.Show`.** Use the custom API:
  - `LsDialog.Success(msg[, title])` — check icon, auto-closes after ~2.5s (still closable)
  - `LsDialog.Error(msg[, title])` — X icon + short horizontal **shake**
  - `LsDialog.Warning(msg[, title])`, `LsDialog.Info(msg[, title])`
  - `LsDialog.Confirm(msg[, title], yesText, noText) As Boolean` — safe option focused by default
  - `Toast.Show(msg[, kind])` — non-blocking card that slides in bottom-right and fades out
  - `Validator.SetError(control, msg)` / `Validator.Clear(control)` / `Validator.ClearAll(container)` —
    thick navy underline + small message under the field + small shake; clears as soon as the user edits.
- Animations: fade + slide-in on open, fade-out on close, dimmed overlay behind modal dialogs,
  hover/press states on buttons. Use a WinForms `Timer` (~15ms) with easing; keep animations < 250ms.
  Enable `DoubleBuffered` to prevent flicker.
- Prefer inline validation over popups. Use dialogs for confirmations, errors from the system, and results.

---

## Coding conventions

- `Option Strict On`, `Option Explicit On`, `Option Infer On` in every file / project settings.
- PascalCase for types/methods, camelCase for locals, `_camelCase` for private fields.
- Forms/UserControls contain UI logic only; SQL lives in `Data\*Repository.vb`.
- Use `Using` blocks for connections, commands and readers.
- **Avoid large hand edits to `*.Designer.vb`.** Keep designer files minimal; build complex/dynamic layouts in code
  (e.g., a `BuildLayout()` method called from the constructor). Never leave a designer file uncompilable.
- Small, focused files. Comment the *why*, not the *what*.
- Commit after each completed step: `git add -A && git commit -m "<phase>: <what>"`.

---

## Phases (update status as work progresses)

- [x] **Phase 1 – Foundation:** solution/project, App.config, Db, Theme, LsDialog/Toast/Validator, `schema.sql`, `seed.sql`
  (temporary `Forms\DemoForm.vb` test bench is the startup form until Phase 2 replaces it with LoginForm — delete it then)
- [x] **Phase 2 – Login & security:** LoginForm, BCrypt, lockout, Session, permissions, MainForm shell + sidebar, audit log, ForgotPasswordForm (SMTP)
  (Core\Auth.vb holds all sign-in/lockout/reset rules; Forms: LoginForm, MainForm, ChangePasswordDialog, ForgotPasswordDialog;
  modules show Modules\PlaceholderView until their phase — swap them in MainForm.CreateView. SMTP password is stored with
  AppSettings.SetSecret (DPAPI, LocalMachine) — Phase 3's email settings must use SetSecret, not SetValue.)
- [x] **Phase 3 – Settings:** user accounts (create/edit/deactivate/reset password, role), role permissions, packages, add-ons, business info, logo, signature, SMTP config
  (Modules\SettingsView + Modules\Settings\*Page; rules in Core\UserAdmin, PricingAdmin, StudioAdmin — each calls
  Session.Demand(SETTINGS), returns AdminResult with per-field errors, writes audit in the same transaction. Logo/signature
  files live in %ProgramData%\LenSync\branding (path in settings). Temporary passwords are shown once via TempPasswordDialog.)
- [x] **Phase 4 – Add Service (bookings + billing in one module):** bookings CRUD, unpaid list, billing computation, discount, payment method, save (DB transaction), invoice preview/print, void sale (admin)
  (Modules\AddServiceView = tabs Bookings / Billing / Sales in Modules\AddService\*Page; rules in Core\BookingAdmin and
  Core\Billing (pure math `Compute`/`ValidateBill`/`PaymentProblems` + `CompleteSale`, `VoidSale`, `RecordPrint`).
  CompleteSale re-prices package/add-on lines from the DB and refuses if the balance differs from what the cashier saw.
  Max 12 lines per bill (one half-letter receipt). Void returns the booking to Unpaid. "Shoot done now (walk-in)" saves a
  booking straight to Unpaid. Receipt prints are counted in transactions.printed_count; the printer name goes to the audit
  log (RECEIPT_PRINT); copies after the first print "REPRINT · COPY n". Dialogs: BookingDialog, BillingDialog,
  DiscountDialog, OtherItemDialog, ReasonDialog (cancel/void), ReceiptDialog.)
- [x] **Phase 5 – Dashboard:** today's services, today's sales, 7-day chart, recent transactions, auto-refresh after sale
  (Modules\DashboardView; data from Core\DashboardService.Load (DASHBOARD) via Data\DashboardRepository. "Sales" = totals
  of Completed receipts by issue date; voided never counted. Refreshes on AppEvents.SalesChanged and every 60 s; refresh
  errors after the first load show as a quiet status line, not a dialog. Tiles (UI\Controls\StatTile) and recent receipts
  click through to Add Service only for users with ADD_SERVICE (MainForm implements Modules.IModuleHost.OpenModule(key, tab)).
  7-day chart (now SalesChart with Daily/Weekly/Monthly, see Phase 7): UI\Controls\WeekChart (custom-drawn: amounts on the bars, no y-axis, today in ink inside viewfinder
  brackets, zero days as a stub, hover/arrow-key detail card, click -> Add Service > Sales). It replaced the
  DataVisualization chart (ChartStyle removed 2026-11-11); the DataVisualization reference is still in the project.)
- [x] **Phase 6 – Reports:** report type selector (daily sales, transactions, by payment method, by staff, by package, downpayments), date range, preview/print with proof footer (generated by, printer, date/time, report no., verification code, owner signature), VerifyReportView
  Done and checked in the running app by the user. Agreed with the user:
  Verify lives only inside Reports (REPORTS permission); every print gets a NEW report no. + code (no reprints of an old
  number); "sales" = Completed receipts by issue date.
  Core: Models\Reports.vb, Data\ReportRepository.vb, Core\ReportService.vb (Build, ComputeHash, ComputeCode, Issue,
  History, Verify; audit REPORT_PRINT / REPORT_VERIFY), Printing\PrintKit.vb (shared print helpers; InvoicePrinter uses
  it; receipts verified pixel-identical to Phase 5), Printing\ReportPrinter.vb (letter pages, repeated table headers,
  signature, proof footer).
  UI: Modules\ReportsView (tabs) + Modules\Reports\CreateReportPage (type/period/From-To on the left, UI\Controls\
  PagePreview on the right; Print rebuilds the report first and refuses if the figures changed since the preview, then
  ChoosePrinter -> Issue -> Print), HistoryPage ("Open again" -> ReportsView.OpenAgain -> CreateReportPage.Apply),
  VerifyPage + UI\Controls\VerifyResultCard. LsDatePicker gained DateFormat/ShowIcon.
  PagePreview zoom (user request): "−  Fit width  +" pill top-right (middle toggles Fit width / Whole page), 25–200% of
  real paper size, Ctrl+wheel (anchored at the mouse), Ctrl+Plus/Minus/0; zoomed in = drag or Shift+wheel to move.
- [ ] **Phase 7 – Testing & handover:** test cases mapped to ISO 25010, fixes, installer, user manual
  Panel revisions (2026-11-24; existing DBs: run `database/migrations/2026-11-24/001_panel-revisions.sql` once):
  1 cancel reason stored in closed_reason and shown as a Reason column (Bookings > Cancelled/Voided);
  2 tax (see rule 5; BillSummary, receipt, reports: Tax collected, Daily/Staff tax columns);
  3 compact receipt (footer follows the totals, page height = content); 4 void moved to Billing (`Billing.VoidBill`,
  Billing tab "Void bill" + "Void bill..." inside BillingDialog; Sales has no void; old Voided receipts still display);
  5 deactivate confirm "Yes, deactivate"/"No, keep active"; 6 Dashboard chart = `UI\Controls\SalesChart` with a
  Daily (7 days) / Weekly (8 weeks, Mon start) / Monthly (6 months) LsSelect in the card header (WeekChart removed);
  7 Create report: filters in one row on top, preview below, print bar (summary, pages, Print report) underneath;
  8 tiles: "Today's revenue", "Shoots today", "Awaiting payment" (Receipts today removed); 9 Verify removed (above).
  Reports summary "Voided bills" counts bookings voided in the period.
  Regression harness is now IN THE REPO: `tests\LenSync.Regression` (C# net48, references the built LenSync.exe,
  App.config -> throwaway lensync_test). Run `powershell -ExecutionPolicy Bypass -File tests\LenSync.Regression\run-regression.ps1`
  (rebuilds lensync_test from schema+seed, builds, runs; results.csv + screenshots in tests\LenSync.Regression\out, gitignored).
  It has a Bot that answers CardWindow popups (handlers are dequeued before they run and clicks are posted with
  BeginInvoke: a click that opens a modal dialog would otherwise re-enter the bot) and a layout sweep that flags
  overlapping / out-of-page controls on every tab at 1032x640 and 1366x768. 2026-11-24: 74/74 pass.
  Fixed from that run: seed.sql collation error (closed_reason UPDATE), toolbar overlap on small windows
  (ModulePage.LayoutToolbar now wraps filters to a 2nd row), Reports filter row overflow (icons drop when tight),
  Email page SSL checkbox/notice outside the page, clipped columns (Dashboard recent, Billing, Bookings, Sales),
  receipt preview too small, weekly chart "This week" label clipped.
  Full regression (2026-11-11): 245 checks pass on a throwaway lensync_test (FS 107, SEC 94, REL 12, PERF 3, USA 29),
  incl. lockout, reset codes, role access, re-pricing, rollback mid-save (rename transaction_items), void, dashboard,
  reports, every tab and dialog rendered at 1032x594. Fixes from it: column widths at 1080p/150% (Sales receipt no. /
  cashier, Users name "(you)", Dashboard schedule name). The harness lives outside the repo (scratchpad) and writes
  results.csv with IDs per ISO area; open decisions: add it to the repo as tests\, installer tool, document format.
  E-signature (2026-11-11, user request): the owner's signature is DRAW-ONLY (user removed the upload button; logo
  is still uploaded). Settings > Studio > "Draw..." opens Forms\SignaturePadDialog
  (UI\Controls\SignaturePad: mouse/touch/pen strokes, Undo/Clear/Ctrl+Z, ToImage = transparent PNG cropped to the ink).
  The drawing goes to a temp "signature-drawn-*.png" and is saved by StudioAdmin.SaveStudio like an upload (audit
  "e-signature drawn on screen"); ReportPrinter already prints it above "Owner's signature".
  Login redesign 2 (2026-12-21, user request: full screen, web-page look, minimalist but dynamic, no ripple, no
  database status, the SAME layout in all three LenSync systems — LenSyncAccounting frmLogin and lensync-studio-sms
  LoginForm were rebuilt to match with their own kits): one navy stage (`LoginForm.LoginStage`) = top bar (logo,
  LENSYNC, live date/time, window buttons), hero left (eyebrow, 2-line headline white/gold, tagline, 3 glass chips),
  white card right (`LoginCard`: studio logo/name/address, Welcome back, fields, Forgot password, gold `LoginButton`
  with sliding arrow + bouncing dots while busy), footer line. Soft out-of-focus lights drift upwards (sprites drawn
  straight onto the window over a cached scene bitmap, ~8% of one core idle); pieces fade in, card rises. Narrow
  (<1000px) = card only; short = studio row hidden. No sign-up/remember-me (admin creates accounts). The user's shutter logo (navy and gold, replaced 2026-12-17,
  kept as the brand image) is embedded: `Assets\lensync-logo.png` + `Assets\lensync.ico` (exe/window icon) via `UI\Brand`.
  Cashier = POS (confirmed with the user): bookings (new/edit/cancel with reason) + billing + payment + receipt, all under
  ADD_SERVICE; only void needs VOID_SALE. Open idea: rule for cancelling a booking that has a downpayment.
- [x] **Phase 8 – Panel revisions (2026-12):** spec in `docs/REVISIONS-2026-12.md`
  - [x] Quick UI fixes (items 5, 15, 19: Billing header = booking no. in TitleLarge; PagePreview pill removed, "Ctrl + scroll to zoom" tag top-right; `LsDialog.ConfirmDiscard` = keep option primary/first/focused, used by Billing cancel, tab-leave, deactivate user/package, shoot-not-due)
  - [x] Payments and receipt (items 9, 10, 12; existing DBs: run `database/migrations/2026-12-11/002_terms-of-payment.sql`
    once — later Phase 8 steps append to it). BillingDialog: Cash | E-Payment + provider, "Terms of payment" block
    (left column, grid shortened); receipt: inclusions under the package line (max 2 lines, current package text),
    "Paid via" = E-Payment label, TERMS OF PAYMENT block. Worst case (12 lines + inclusions + discount + logo) = 603 pt
    of 612. Narrow "Paid via" columns (Sales, Transactions report) still show the provider name only.
  - [x] Remove add-ons (item 11): Settings has no Add-ons tab, Billing has no add-on picker; `PriceItemKind` is gone
    (PricingAdmin/PriceItemRepository/PriceItemDialog/PricingPage are package-only). New bills refuse `Addon` lines;
    old ones still print and count. Other item suggests past extras (`PriceItemRepository.PastExtras`: completed
    Other + old Addon lines, last price per description, loaded in `Billing.StartBill` as `BillStart.PastExtras`;
    ↓ / F4 or the "↓ n used before" hint opens a PopupList). By package report: Packages + "Other items" (all non-package lines).
  - [x] Billing-only bookings (items 1-4, 6-8; existing DBs: run `database/migrations/2026-12-11/003_billing-only.sql` after
    the other two migrations — all three are safe to re-run in order). Status `Approved` replaces `Unpaid`; `Pending`
    is the booking system's and every `BookingRepository` query leaves it out. `bookings.source` = Booking system / Walk-in.
    Screen status = `Booking.DisplayStatus` (Needs downpayment / Downpaid / Fully paid / Voided / Cancelled). Bookings tab:
    Bill now, Record downpayment (`Forms\DownpaymentDialog`, `BookingAdmin.RecordDownpayment`, audit DOWNPAYMENT), History
    (`Forms\BookingHistoryDialog`, also a click on the status pill; `BookingAdmin.History` from bookings + transactions +
    audit_logs), "Paid via" column. Billing tab: "Walk-in bill" (`Forms\WalkInDialog`, `BookingAdmin.CreateWalkIn`, audit
    WALKIN_CREATE) opens the bill right away. BookingDialog, BookingAdmin.Save/MarkDone/Cancel removed.
    Regression harness ported to billing-only (81/81 pass, 2026-12-11); its layout sweep now also fails on grid columns
    squeezed below their header and on clipped status pills (`GridProblems`). LsGrid: status columns size to their widest
    pill (never fill); `AddTextColumn(..., fitContent:=True)` for IDs/amounts that must never be cut (booking no., receipt
    no., money). Dashboard "Today's schedule" rows are two-line (name over time) so the pill always fits.
  - [x] Dashboard and reports (items 13, 14, 16): "Balance" tile = Σ(package price − downpayment) on Approved bookings
    (`DashboardRepository.OpenBalance`, note "n bookings", click -> Add Service > Bookings). "Print report" opens
    `Forms\ReportPreviewDialog` (PagePreview with `WheelTurnsPages`, Previous/Next, Page n of N, Print report/Close);
    its Print runs `CreateReportPage.PrintFromPreviewAsync` (rebuild + hash compare -> printer -> Issue -> print) and
    calls `dlg.ShowPrinter` after every ShowData (the old ReportPrinter is disposed). Report signatures follow the
    last table (new page only if they don't fit); the owner's signature scales up/down into its box, aspect kept.
  - [x] Admin code and larger type (items 17, 18; existing DBs: run `database/migrations/2026-12-11/004_admin-code.sql`).
    `password_resets.purpose` = PasswordReset / AdminGrant (every repository query and `MarkUsed` filter by it and by
    user). `UserAdmin.CreateUser/UpdateUser(..., approval)`: giving the Admin role needs `AdminApproval` (emailed code
    via `UserAdmin.RequestAdminCode`, or the Admin's password only after the code could not be sent on this PC; 5 wrong
    passwords = 5-minute lock); without it the only error is on `UserAdmin.ApprovalField`. The code is used up inside
    the save transaction; audit ADMIN_CODE_SENT / ADMIN_APPROVAL_FAILED / ADMIN_APPROVED. `Auth.CheckCode` +
    `Auth.SendCodeEmail` are shared with forgot password. UI: `Forms\AdminCodeDialog` (runs the save itself so a wrong
    code stays on the card), hint under Role in UserDialog. Fonts: Body/Label 11/10 pt, page title 18, module title 22,
    TitleLarge 24, new `Theme.Tab`/`TabBold` (12, LsTabs) and `Theme.Section` (13, Dashboard card titles).
    Regression 91/91 incl. L90-L96, U22-U24.
  - [x] Regression and docs (2026-12-11): harness covers every Phase 8 item — Approved-only lists (L11, L21), payment
    status text (L11b), walk-in (L11e, U08b/c), downpayment (L11c/d, U05/U06), history (L11f, U07), E-Payment ref on
    the bill (L22), Addon lines refused + no Add-ons tab (L23, U25), Other item suggestions (L24), receipt with
    inclusions ≤ half letter unclamped (L25), signatures after the last table (L26), Balance tile (L14, U01b), report
    preview window and no number on Close (U17b/c), admin code + password fallback (L90-L96, U22-U24), Keep before
    Discard (U19, U26). **103/103 pass**, layout sweep clean at 1032x640 and 1366x768. Manual sections/screenshots to update:
    `docs/MANUAL-UPDATES-2026-12.md` (docs/LENSYNC-User-Manual.docx not rewritten yet; do it only when asked).

### Review pass (2026-12-22): bug fixes and small improvements, no schema change

- **E-wallet reference used twice:** `Billing.CompleteSale` and `BookingAdmin.RecordDownpayment` refuse a GCash/Maya reference that is
  already on another receipt or downpayment (`TransactionRepository.ReferenceUsedOn`) unless `AllowReusedReference`; the screen asks
  with `FormErrors.ConfirmReusedReference` ("Check the number" / "Record anyway") and the reuse goes to the audit log.
- **Search past the newest 1,000 rows:** Bookings and Sales load `ListLimit` rows; when the list was cut, typing also searches the
  database (350 ms pause, `Db.LikeText`). Both also find a reference number.
- `StudioAdmin.SaveStudio/SaveEmail` save all settings + audit in one transaction (`AppSettings.SetValue/SetSecret(conn, tx, ...)`);
  old pictures are deleted only after the commit.
- `PasswordResetRepository.Discard`: a code whose email failed no longer blocks "Send again" for 60 seconds.
- `BookingAdmin.CreateWalkIn` skips booking numbers the booking system already used.
- Never measure time with `Environment.TickCount` (it wraps after 24.9 days of Windows uptime): use `Stopwatch`.
- **Downpayments** report (`ReportType.Downpayments`, key DOWNPAYMENTS): money by the day it was received
  (`downpayment_at`), including open, voided and cancelled bookings; Pending stays out. It has its own summary, and
  `ReportData.NetSales` / `report_logs.total_amount` holds the money received (`MainFigureLabel`). The sales reports are unchanged:
  they count a downpayment on the day of its receipt. Refunds are not recorded anywhere (the report says so).
- Reactivating a deactivated Admin needs the `AdminApproval` too (`UserAdmin.SetActive(id, True, approval)`, `AdminCodeDialog`).
- **Permissions are live:** MainForm reads the account every 20 s (`Auth.ReadAccess` off the UI thread, `Auth.ApplyAccess`). The
  session follows at once; the sidebar and view follow when no dialog is open; a deactivated account is logged out.
  A view that shows things by permission must be rebuilt in `MainForm.ShowAccessChange` (now Dashboard and Add Service).
- Regression checks L30-L37, U06b, U06c, U27, U28, C03-C05 (**118/118 pass**). Run it once at a time: every run rebuilds the same `lensync_test`.

## Default seed login (development only)

- Username `admin` / password `Admin@123` — force change on first login.
