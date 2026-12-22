using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LenSync;
using LenSync.Core;
using LenSync.Data;
using LenSync.Models;
using LenSync.Modules;
using LenSync.Modules.AddService;
using LenSync.Modules.Reports;
using LenSync.Modules.Settings;
using LenSync.UI.Controls;

static class H
{
    public static readonly List<string[]> Results = new List<string[]>();
    public static string Out;
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static bool Check(string id, string area, string name, bool ok, string detail = "")
    {
        Results.Add(new[] { id, area, ok ? "PASS" : "FAIL", name, detail ?? "" });
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {id} [{area}] {name}{(string.IsNullOrEmpty(detail) ? "" : " :: " + detail)}");
        return ok;
    }

    public static void Try(string id, string area, string name, Func<string> test)
    {
        try { var detail = test(); Check(id, area, name, detail == null || !detail.StartsWith("FAIL"), detail); }
        catch (Exception ex) { Check(id, area, name, false, "EXCEPTION " + ex.GetType().Name + ": " + ex.Message); }
    }

    public static object Field(object o, string name)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType)
        {
            var f = t.GetField(name, All);
            if (f != null) return f.GetValue(o);
        }
        throw new MissingFieldException(o.GetType().Name, name);
    }

    public static T Field<T>(object o, string name) => (T)Field(o, name);

    public static void Click(Control c) =>
        typeof(Control).GetMethod("OnClick", All).Invoke(c, new object[] { EventArgs.Empty });

    /// <summary>Click after the current handler returns (a click that opens a modal dialog must not block the bot).</summary>
    public static void ClickLater(Control c) => c.BeginInvoke(new Action(() => Click(c)));

    public static IEnumerable<Control> Tree(Control root)
    {
        foreach (Control c in root.Controls)
        {
            yield return c;
            foreach (var d in Tree(c)) yield return d;
        }
    }

    public static T Find<T>(Control root) where T : Control => Tree(root).OfType<T>().FirstOrDefault(c => c.Visible || true);

    public static void Snap(Control c, string name)
    {
        try
        {
            using (var bmp = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height)))
            {
                c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                bmp.Save(Path.Combine(Out, name + ".png"));
            }
        }
        catch (Exception ex) { Console.WriteLine("snap failed " + name + ": " + ex.Message); }
    }

    public static decimal Dec(string sql, params object[] kv) => Convert.ToDecimal(Db.Query(sql, P(kv)).Rows[0][0]);
    public static string Str(string sql, params object[] kv) { var v = Db.Query(sql, P(kv)).Rows[0][0]; return v is DBNull ? null : Convert.ToString(v); }
    static MySql.Data.MySqlClient.MySqlParameter[] P(object[] kv)
    {
        var list = new List<MySql.Data.MySqlClient.MySqlParameter>();
        for (int i = 0; i < kv.Length; i += 2) list.Add(Db.P((string)kv[i], kv[i + 1]));
        return list.ToArray();
    }
}

/// <summary>Answers popups the way a user would. Each handler gets every open card window; returning true consumes it.</summary>
class Bot
{
    readonly List<(string what, Func<Form, bool> handle)> _queue = new List<(string, Func<Form, bool>)>();
    readonly Dictionary<Form, DateTime> _seen = new Dictionary<Form, DateTime>();
    readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 120 };
    public readonly List<string> Unexpected = new List<string>();

    public Bot() { _timer.Tick += (s, e) => Tick(); _timer.Start(); }

    public void Expect(string what, Func<Form, bool> handle) => _queue.Add((what, handle));
    public int Pending => _queue.Count;
    public void Clear() => _queue.Clear();

    bool _inTick;

    void Tick()
    {
        if (_inTick) return;   // a handler's click may run a modal loop that ticks us again
        _inTick = true;
        try { TickCore(); } finally { _inTick = false; }
    }

    void TickCore()
    {
        foreach (var f in Application.OpenForms.Cast<Form>().ToList())
        {
            var tn = f.GetType().Name;
            if (!(f is LenSync.UI.Dialogs.CardWindow) || !f.Visible || f.IsDisposed) continue;
            if (!_seen.ContainsKey(f)) _seen[f] = DateTime.Now;
            if ((DateTime.Now - _seen[f]).TotalMilliseconds < 500) continue;   // let the open animation finish
            if (_queue.Count > 0)
            {
                var item = _queue[0];
                _queue.RemoveAt(0);
                bool done;
                try { done = item.handle(f); }
                catch (Exception ex) { Unexpected.Add($"bot handler '{item.what}' threw {ex.Message}"); done = true; }
                if (done) { _seen.Remove(f); return; }
                _queue.Insert(0, item);
            }
            // A message box nobody expected (e.g. an error) that has waited 2.5 s: record it and close it.
            if (tn == "LsDialogWindow" && (DateTime.Now - _seen[f]).TotalMilliseconds > 2500)
            {
                Unexpected.Add($"{H.Field(f, "_title")}: {H.Field(f, "_message")}");
                H.ClickLater(H.Field<Control>(f, "_yes"));
                _seen.Remove(f);
                return;
            }
        }
    }

    // ---- common handlers
    public static Func<Form, bool> Message(string titleContains, bool yes, Action<Form> inspect = null) => f =>
    {
        if (f.GetType().Name != "LsDialogWindow" || !((string)H.Field(f, "_title")).Contains(titleContains)) return false;
        inspect?.Invoke(f);
        H.ClickLater(H.Field<Control>(f, yes ? "_yes" : "_no"));
        return true;
    };

    public static Func<Form, bool> Reason(string text, Action<Form> inspect = null) => f =>
    {
        if (f.GetType().Name != "ReasonDialog") return false;
        inspect?.Invoke(f);
        H.Field<Control>(f, "_txtReason").Text = text;
        H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
        return true;
    };
}

static class Program
{
    static Bot bot;
    static int adminId;

    [STAThread]
    static int Main(string[] args)
    {
        H.Out = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        Directory.CreateDirectory(H.Out);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        var uiErrors = new List<string>();
        Application.ThreadException += (s, e) => { uiErrors.Add(e.Exception.ToString()); Console.WriteLine("UI EXCEPTION " + e.Exception); };
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), Size = new Size(10, 10) };
        host.Shown += async (s, e) =>
        {
            try { await RunAll(); }
            catch (Exception ex) { H.Check("FATAL", "-", "harness crashed", false, ex.ToString()); }
            foreach (var u in uiErrors) H.Check("UIEX", "REL", "unhandled UI exception", false, u);
            foreach (var u in bot?.Unexpected ?? new List<string>()) H.Check("DLG", "USA", "unexpected dialog", false, u);
            host.Close();
        };
        Application.Run(host);

        File.WriteAllLines(Path.Combine(H.Out, "results.csv"),
            new[] { "id,area,result,name,detail" }.Concat(H.Results.Select(r => string.Join(",", r.Select(x => "\"" + x.Replace("\"", "'").Replace("\r", " ").Replace("\n", " ") + "\"")))));
        var fails = H.Results.Count(r => r[2] == "FAIL");
        Console.WriteLine($"TOTAL {H.Results.Count}  PASS {H.Results.Count - fails}  FAIL {fails}");
        return fails == 0 ? 0 : 1;
    }

    static Task Wait(int ms) => Task.Delay(ms);

    static async Task WaitFor(Func<bool> cond, int timeoutMs = 6000)
    {
        var sw = Stopwatch.StartNew();
        while (!cond() && sw.ElapsedMilliseconds < timeoutMs) await Task.Delay(100);
    }

    static async Task RunAll()
    {
        bot = new Bot();
        Logic();
        await Ui();
        await CashierUi();
    }

    // =============================================================================================== logic
    static Booking BookingByNo(string suffix) =>
        BookingAdmin.List(BookingFilter.All).First(b => b.BookingNo.EndsWith(suffix));

    static AdminResult Bill(Booking b, decimal? expectedOverride = null, string method = "Cash", decimal tendered = 0m)
    {
        var start = Billing.StartBill(b.Id);
        var lines = Billing.InitialLines(start.Booking);
        var t = Billing.Compute(lines, null, start.Booking.Downpayment, start.TaxRate);
        var req = new SaleRequest
        {
            BookingId = b.Id, Lines = lines, PaymentMethod = method, ReferenceNo = method == "Cash" ? "" : "GC-BILL-" + b.Id.ToString("0000"),   // one number per payment
            AmountTendered = tendered > 0 ? tendered : t.BalanceDue, ExpectedBalance = expectedOverride ?? t.BalanceDue
        };
        return Billing.CompleteSale(req);
    }

    static void Logic()
    {
        var sign = Auth.SignIn("admin", "Admin@123");
        if (!H.Check("L00", "SEC", "admin signs in on lensync_test", sign.Status == SignInStatus.Success, sign.Status.ToString())) return;
        adminId = Session.CurrentUserId;

        // ---- #17 admin approval: a new Admin needs the emailed code (or, when no email can be sent, the Admin's password)
        var adminRole = UserAdmin.ListRoles().First(r => r.IsAdmin);
        H.Try("L90", "SEC", "creating an Admin without approval is refused (only the approval error, nothing saved)", () =>
        {
            var r = UserAdmin.CreateUser("Second Admin", "admin.two", "", adminRole.Id);
            var rows = H.Dec("SELECT COUNT(*) FROM users WHERE username='admin.two'");
            return !r.Ok && r.Errors.All(e => e.Key == UserAdmin.ApprovalField) && rows == 0m ? r.Errors[0].Value : "FAIL " + string.Join("; ", r.Errors.Select(e => e.Key + ":" + e.Value));
        });
        H.Try("L91", "SEC", "a password is refused until the code email has failed", () =>
        {
            var r = UserAdmin.CreateUser("Second Admin", "admin.two", "", adminRole.Id, new AdminApproval { Password = "Admin@123" });
            return !r.Ok ? r.Errors[0].Value : "FAIL created with a password while email was never tried";
        });
        H.Try("L92", "SEC", "no SMTP on lensync_test: RequestAdminCode falls back to the password", () =>
        {
            var q = UserAdmin.RequestAdminCode();
            return q.Status == AdminCodeStatus.Unavailable ? q.Message : "FAIL " + q.Status;
        });
        H.Try("L93", "SEC", "wrong password: refused, tries left shown, audited", () =>
        {
            var r = UserAdmin.CreateUser("Second Admin", "admin.two", "", adminRole.Id, new AdminApproval { Password = "wrong-pass" });
            var audits = H.Dec("SELECT COUNT(*) FROM audit_logs WHERE action='ADMIN_APPROVAL_FAILED'");
            return !r.Ok && r.Errors[0].Value.Contains("tries left") && audits >= 1m ? r.Errors[0].Value : "FAIL " + (r.Ok ? "created" : r.Errors[0].Value);
        });
        H.Try("L94", "SEC", "right password: Admin created, ADMIN_APPROVED in the audit log", () =>
        {
            var r = UserAdmin.CreateUser("Second Admin", "admin.two", "", adminRole.Id, new AdminApproval { Password = "Admin@123" });
            var audits = H.Dec("SELECT COUNT(*) FROM audit_logs WHERE action='ADMIN_APPROVED' AND details LIKE '%admin.two%'");
            return r.Ok && audits == 1m ? "created" : "FAIL " + (r.Ok ? "no audit" : r.Errors[0].Value);
        });
        H.Try("L95", "SEC", "promote to Admin with an emailed code: works once; the same code can't approve again", () =>
        {
            var cashierRole = UserAdmin.ListRoles().First(r => r.Name == "Cashier");
            var a = (string)UserAdmin.CreateUser("Promote Me", "promote.me", "", cashierRole.Id).Value;
            var b = (string)UserAdmin.CreateUser("Promote Too", "promote.too", "", cashierRole.Id).Value;
            var idA = (int)H.Dec("SELECT id FROM users WHERE username='promote.me'");
            var idB = (int)H.Dec("SELECT id FROM users WHERE username='promote.too'");
            // Stands in for the email: store a known code the way RequestAdminCode does.
            PasswordResetRepository.Create(adminId, Passwords.HashResetCode("482913"), Passwords.ResetCodeMinutes, PasswordResetRepository.PurposeAdminGrant);
            var wrong = UserAdmin.UpdateUser(idA, "Promote Me", "", adminRole.Id, new AdminApproval { Code = "000000" });
            var ok = UserAdmin.UpdateUser(idA, "Promote Me", "", adminRole.Id, new AdminApproval { Code = "482913" });
            var again = UserAdmin.UpdateUser(idB, "Promote Too", "", adminRole.Id, new AdminApproval { Code = "482913" });
            var roleA = H.Dec("SELECT role_id FROM users WHERE id=@id", "@id", idA);
            var roleB = H.Dec("SELECT role_id FROM users WHERE id=@id", "@id", idB);
            UserAdmin.SetActive(idA, false); UserAdmin.SetActive(idB, false);
            return !wrong.Ok && ok.Ok && !again.Ok && roleA == adminRole.Id && roleB == cashierRole.Id
                ? "wrong: " + wrong.Errors[0].Value + " | reuse: " + again.Errors[0].Value
                : $"FAIL wrong {wrong.Ok} ok {ok.Ok} again {again.Ok} roles {roleA}/{roleB}";
        });
        H.Try("L96", "SEC", "a forgot-password code can't approve an Admin (separate purpose)", () =>
        {
            var cashierRole = UserAdmin.ListRoles().First(r => r.Name == "Cashier");
            UserAdmin.CreateUser("Promote Three", "promote.three", "", cashierRole.Id);
            var id = (int)H.Dec("SELECT id FROM users WHERE username='promote.three'");
            PasswordResetRepository.Create(adminId, Passwords.HashResetCode("551177"), Passwords.ResetCodeMinutes);
            var r = UserAdmin.UpdateUser(id, "Promote Three", "", adminRole.Id, new AdminApproval { Code = "551177" });
            UserAdmin.SetActive(id, false);
            return !r.Ok ? r.Errors[0].Value : "FAIL a reset code approved an Admin";
        });
        // Leave the second Admin inactive so later checks see the seed's single active Admin.
        UserAdmin.SetActive((int)H.Dec("SELECT id FROM users WHERE username='admin.two'"), false);

        // ---- #2 tax
        H.Try("L01", "FS", "tax: 500,000 at 6% = 30,000; total 530,000", () =>
        {
            var lines = new List<BillLine> { new BillLine { ItemType = ItemTypes.Package, Description = "P", Qty = 1, UnitPrice = 500000m } };
            var t = Billing.Compute(lines, null, 0m, 6m);
            return t.TaxAmount == 30000m && t.Total == 530000m ? $"tax {t.TaxAmount} total {t.Total}" : $"FAIL tax {t.TaxAmount} total {t.Total}";
        });
        H.Try("L02", "FS", "tax is on the discounted amount; downpayment comes off after tax", () =>
        {
            var lines = new List<BillLine> { new BillLine { ItemType = ItemTypes.Package, Description = "P", Qty = 1, UnitPrice = 500000m } };
            var t = Billing.Compute(lines, new Discount { Kind = DiscountTypes.Percent, Value = 10m, Reason = "x" }, 50000m, 6m);
            return t.TaxAmount == 27000m && t.Total == 477000m && t.BalanceDue == 427000m ? "27,000 / 477,000 / 427,000" : $"FAIL {t.TaxAmount} {t.Total} {t.BalanceDue}";
        });
        H.Try("L03", "FS", "StartBill carries the studio tax rate (6)", () =>
        {
            var s = Billing.StartBill(BookingByNo("0001").Id);
            return s.TaxRate == 6m ? "6" : "FAIL " + s.TaxRate;
        });
        H.Try("L04", "FS", "completed sale stores tax_rate/tax_amount and total incl. tax (BK-0001: 2,500 + 6% - 500 dp)", () =>
        {
            var r = Bill(BookingByNo("0001"));
            if (!r.Ok) return "FAIL " + string.Join("; ", r.Errors.Select(e => e.Value));
            var id = ((SaleOutcome)r.Value).TransactionId;
            var row = Db.Query("SELECT tax_rate, tax_amount, total, balance_due FROM transactions WHERE id = @id", Db.P("@id", id)).Rows[0];
            var ok = (decimal)row["tax_rate"] == 6m && (decimal)row["tax_amount"] == 150m && (decimal)row["total"] == 2650m && (decimal)row["balance_due"] == 2150m;
            var receipt = Billing.LoadReceipt(id);
            ok &= receipt.TaxAmount == 150m && receipt.TaxRate == 6m;
            return (ok ? "" : "FAIL ") + $"rate {row["tax_rate"]} tax {row["tax_amount"]} total {row["total"]} balance {row["balance_due"]}";
        });
        H.Try("L05", "REL", "tax rate changed while the bill was open -> sale refused", () =>
        {
            var b = BookingByNo("0002");
            var s = Billing.StartBill(b.Id);
            var expected = Billing.Compute(Billing.InitialLines(s.Booking), null, s.Booking.Downpayment, s.TaxRate).BalanceDue;
            AppSettings.SetValue(AppSettings.TaxRate, "12.00");
            try
            {
                var r = Bill(b, expected);
                return !r.Ok && r.Errors.Any(e => e.Value.Contains("tax rate")) ? r.Errors[0].Value : "FAIL saved anyway";
            }
            finally { AppSettings.SetValue(AppSettings.TaxRate, "6.00"); }
        });
        H.Try("L06", "FS", "tax rate 0 -> no tax (BK-0002 GCash)", () =>
        {
            AppSettings.SetValue(AppSettings.TaxRate, "0");
            try
            {
                var r = Bill(BookingByNo("0002"), method: "GCash");
                if (!r.Ok) return "FAIL " + r.Errors[0].Value;
                var id = ((SaleOutcome)r.Value).TransactionId;
                var tax = H.Dec("SELECT tax_amount FROM transactions WHERE id=@id", "@id", id);
                var total = H.Dec("SELECT total FROM transactions WHERE id=@id", "@id", id);
                return tax == 0m && total == 1200m ? "tax 0, total 1,200" : $"FAIL tax {tax} total {total}";
            }
            finally { AppSettings.SetValue(AppSettings.TaxRate, "6.00"); }
        });

        // ---- #4 void in Billing
        H.Try("L07", "FS", "VoidBill on an Approved booking -> Voided with reason, closer, time and audit", () =>
        {
            var b = BookingByNo("0003");
            var r = Billing.VoidBill(b.Id, "Customer declined the photos");
            if (!r.Ok) return "FAIL " + r.Errors[0].Value;
            var row = Db.Query("SELECT status, closed_reason, closed_by, closed_at FROM bookings WHERE id=@id", Db.P("@id", b.Id)).Rows[0];
            var audit = H.Str("SELECT details FROM audit_logs WHERE action='VOID' AND entity='bookings' AND entity_id=@id ORDER BY id DESC LIMIT 1", "@id", b.Id);
            var ok = (string)row["status"] == "Voided" && (string)row["closed_reason"] == "Customer declined the photos" &&
                     Convert.ToInt32(row["closed_by"]) == adminId && row["closed_at"] != DBNull.Value && audit != null && audit.Contains("voided before payment");
            return (ok ? "" : "FAIL ") + $"{row["status"]} / {row["closed_reason"]} / audit: {audit}";
        });
        H.Try("L08", "REL", "VoidBill refuses: already voided, Pending (booking system), Paid, short reason", () =>
        {
            var again = Billing.VoidBill(BookingByNo("0003").Id, "again please");
            var pending = Billing.VoidBill(PendingId("0006"), "not allowed");
            var paid = Billing.VoidBill(BookingByNo("0001").Id, "not allowed");
            var shortR = Billing.VoidBill(BookingByNo("0004").Id, "x");
            var ok = !again.Ok && !pending.Ok && !paid.Ok && !shortR.Ok && shortR.Errors[0].Key == "reason";
            return (ok ? "" : "FAIL ") + string.Join(" | ", new[] { again, pending, paid, shortR }.Select(x => x.Ok ? "OK?!" : x.Errors[0].Value));
        });
        H.Try("L09", "REL", "a voided booking can't be billed and leaves the Billing list", () =>
        {
            var b = BookingByNo("0003");
            var r = Bill(b);
            var inList = Billing.ListApproved().Any(x => x.Id == b.Id);
            return !r.Ok && !inList ? r.Errors[0].Value : $"FAIL billed={r.Ok} inList={inList}";
        });
        H.Try("L10", "FS", "Bookings > Voided lists it with the reason", () =>
        {
            var v = BookingAdmin.List(BookingFilter.Voided);
            return v.Count == 1 && v[0].ClosedReason == "Customer declined the photos" && v[0].ClosedAt.HasValue ? v[0].BookingNo : "FAIL " + v.Count;
        });

        // ---- billing-only bookings (Phase 8: items 1, 3, 4, 7, 8)
        H.Try("L11", "FS", "Pending bookings (booking system) never show: not in All, Open or Billing, can't be billed", () =>
        {
            var pendingIds = Db.Query("SELECT id FROM bookings WHERE status='Pending'").Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r[0])).ToList();
            var all = BookingAdmin.List(BookingFilter.All).Select(x => x.Id).ToList();
            var bill = Billing.ListApproved().Select(x => x.Id).ToList();
            var billIt = Billing.CompleteSale(new SaleRequest { BookingId = pendingIds[0], Lines = new List<BillLine>() });
            var ok = pendingIds.Count == 2 && !pendingIds.Any(all.Contains) && !pendingIds.Any(bill.Contains) && !billIt.Ok;
            return (ok ? "" : "FAIL ") + $"{pendingIds.Count} pending hidden; bill -> {(billIt.Ok ? "OK?!" : billIt.Errors[0].Value)}";
        });
        H.Try("L11b", "FS", "display status: Needs downpayment / Downpaid / Fully paid", () =>
        {
            var open = BookingAdmin.List(BookingFilter.Open);
            var words = open.Select(x => x.DisplayStatus).Distinct().OrderBy(x => x).ToList();
            var paid = BookingAdmin.List(BookingFilter.Paid).Select(x => x.DisplayStatus).Distinct().ToList();
            var ok = words.SequenceEqual(new[] { "Downpaid", "Needs downpayment" }) &&
                     open.All(x => x.DisplayStatus == (x.Downpayment > 0 ? "Downpaid" : "Needs downpayment")) && paid.SequenceEqual(new[] { "Fully paid" });
            return (ok ? "" : "FAIL ") + string.Join("/", words) + " | " + string.Join("/", paid);
        });
        H.Try("L11c", "REL", "record downpayment: refuses > package price, e-payment without ref, Cash without method", () =>
        {
            var b = BookingByNo("0005");   // Wedding, no downpayment
            var over = BookingAdmin.RecordDownpayment(new DownpaymentRequest { BookingId = b.Id, Amount = b.PackagePrice + 1m, Method = "Cash" });
            var noRef = BookingAdmin.RecordDownpayment(new DownpaymentRequest { BookingId = b.Id, Amount = 1000m, Method = "GCash" });
            var noMethod = BookingAdmin.RecordDownpayment(new DownpaymentRequest { BookingId = b.Id, Amount = 1000m, Method = "" });
            var ok = !over.Ok && over.Errors[0].Key == "amount" && !noRef.Ok && noRef.Errors[0].Key == "reference" && !noMethod.Ok && noMethod.Errors[0].Key == "method" &&
                     H.Dec("SELECT downpayment FROM bookings WHERE id=@id", "@id", b.Id) == 0m;
            return (ok ? "" : "FAIL ") + string.Join(" | ", new[] { over, noRef, noMethod }.Select(x => x.Ok ? "OK?!" : x.Errors[0].Value));
        });
        H.Try("L11d", "FS", "record downpayment (GCash + ref) saves amount/method/ref/time + DOWNPAYMENT audit; a second one is refused", () =>
        {
            var b = BookingByNo("0005");
            var r = BookingAdmin.RecordDownpayment(new DownpaymentRequest { BookingId = b.Id, Amount = 5000m, Method = "GCash", ReferenceNo = "gc 5647 3829" });
            var again = BookingAdmin.RecordDownpayment(new DownpaymentRequest { BookingId = b.Id, Amount = 100m, Method = "Cash" });
            var row = Db.Query("SELECT downpayment, downpayment_method, downpayment_ref, downpayment_at FROM bookings WHERE id=@id", Db.P("@id", b.Id)).Rows[0];
            var audit = H.Str("SELECT details FROM audit_logs WHERE action='DOWNPAYMENT' AND entity_id=@id ORDER BY id DESC LIMIT 1", "@id", b.Id);
            var ok = r.Ok && !again.Ok && (decimal)row["downpayment"] == 5000m && (string)row["downpayment_method"] == "GCash" &&
                     (string)row["downpayment_ref"] == "GC56473829" && row["downpayment_at"] != DBNull.Value && audit != null && audit.Contains("GC56473829");
            return (ok ? "" : "FAIL ") + $"{row["downpayment"]} {row["downpayment_method"]} {row["downpayment_ref"]}; again -> {(again.Ok ? "OK?!" : again.Errors[0].Value)}; audit {audit}";
        });
        H.Try("L11e", "FS", "walk-in: validates, creates Approved + source Walk-in + BK number + WALKIN_CREATE audit", () =>
        {
            var pkgId = BookingAdmin.ActivePackages().First().Id;
            var bad = BookingAdmin.CreateWalkIn("", "12", null);
            var r = BookingAdmin.CreateWalkIn("Lorna Pascual", "0917 222 3344", pkgId);
            if (!r.Ok) return "FAIL " + r.Errors[0].Value;
            var b = BookingAdmin.List(BookingFilter.Open).First(x => x.Id == (int)r.Value);
            var audit = H.Str("SELECT details FROM audit_logs WHERE action='WALKIN_CREATE' AND entity_id=@id", "@id", b.Id);
            var ok = bad.Errors.Count == 3 && b.Status == "Approved" && b.Source == "Walk-in" && b.BookingNo.StartsWith("BK-") && b.Downpayment == 0m && audit != null;
            return (ok ? "" : "FAIL ") + $"bad -> {bad.Errors.Count} errors; {b.BookingNo} {b.Status} {b.Source}; audit {audit}";
        });
        H.Try("L11f", "FS", "history: received -> downpayment (by whom) -> final payment (receipt, cashier); voided shows the reason", () =>
        {
            var paid = BookingAdmin.History(BookingByNo("0001").Id);
            var voided = BookingAdmin.History(BookingByNo("0003").Id);
            var titles = string.Join(" > ", paid.Select(x => x.Title));
            var ok = titles == "Approved booking received > Downpayment > Final payment" && paid.All(x => x.At.HasValue && x.By.Length > 0) &&
                     paid[2].Detail.Contains("AR-") && voided.Last().Title == "Bill voided" && voided.Last().Detail.Contains("Customer declined the photos");
            return (ok ? "" : "FAIL ") + titles + " | " + string.Join(" > ", voided.Select(x => x.Title));
        });
        H.Try("L12", "FS", "seed cancellation has its reason (fresh install)", () =>
        {
            var c = BookingAdmin.List(BookingFilter.Cancelled).FirstOrDefault(x => x.BookingNo.EndsWith("0008"));
            return c != null && c.ClosedReason.Length > 0 ? c.ClosedReason : "FAIL no reason";
        });

        // ---- #6/#8 dashboard
        H.Try("L13", "FS", "dashboard: 7 / 8 / 6 bars, last bar contains today, revenue = today's completed totals", () =>
        {
            var parts = new List<string>();
            var ok = true;
            var todayTotal = H.Dec("SELECT IFNULL(SUM(total),0) FROM transactions WHERE status='Completed' AND created_at >= CURDATE()");
            foreach (var p in new[] { SalesPeriod.Daily, SalesPeriod.Weekly, SalesPeriod.Monthly })
            {
                var s = DashboardService.Load(p);
                var expected = p == SalesPeriod.Daily ? 7 : p == SalesPeriod.Weekly ? 8 : 6;
                ok &= s.Buckets.Count == expected && s.Buckets.Last().Contains(DateTime.Today) && s.Today.Total == todayTotal &&
                      s.Buckets.Last().Total == (p == SalesPeriod.Daily ? todayTotal : s.Buckets.Last().Total) && s.Buckets.Sum(b => b.Total) >= todayTotal;
                parts.Add($"{p}:{s.Buckets.Count} bars, last {s.Buckets.Last().Total}");
            }
            return (ok ? "" : "FAIL ") + string.Join("; ", parts) + $"; today {todayTotal}";
        });
        H.Try("L14", "FS", "Balance = package price - downpayment on Approved bookings; voided/cancelled/pending not on today's schedule", () =>
        {
            var s = DashboardService.Load(SalesPeriod.Daily);
            var unpaid = (int)H.Dec("SELECT COUNT(*) FROM bookings WHERE status='Approved' AND is_active=1");
            var owed = H.Dec("SELECT IFNULL(SUM(GREATEST(IFNULL(p.price,0) - b.downpayment, 0)),0) FROM bookings b LEFT JOIN packages p ON p.id=b.package_id WHERE b.status='Approved' AND b.is_active=1");
            var voidedToday = s.Schedule.Any(b => b.Status == "Voided" || b.Status == "Cancelled" || b.Status == "Pending");
            return s.OpenBookings == unpaid && s.Balance == owed && !voidedToday ? $"open {s.OpenBookings}, balance {s.Balance}, schedule {s.Schedule.Count}" : $"FAIL open {s.OpenBookings} vs {unpaid}, balance {s.Balance} vs {owed}, voided on schedule {voidedToday}";
        });

        // ---- reports (tax + voided bills, verify removed)
        H.Try("L15", "FS", "every report builds; summary has Tax collected and Voided bills", () =>
        {
            var problems = new List<string>();
            foreach (var t in ReportTypes.All)
            {
                var d = ReportService.Build(t, DateTime.Today.AddDays(-30), DateTime.Today);
                if (t == ReportType.Downpayments) continue;   // money received, not sales: L35
                var keys = d.Summary.Select(k => k.Key).ToList();
                if (!keys.Contains("Tax collected") || !keys.Contains("Voided bills")) problems.Add(t + " summary " + string.Join("/", keys));
            }
            return problems.Count == 0 ? "6 reports" : "FAIL " + string.Join("; ", problems);
        });
        H.Try("L16", "FS", "daily report: tax column sums to Tax collected; net = gross - discounts + tax; voided bills = 1", () =>
        {
            var d = ReportService.Build(ReportType.DailySales, DateTime.Today, DateTime.Today);
            var tbl = d.Tables[0];
            decimal M(string s) => decimal.Parse(s.Replace("₱", "").Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture);
            var tot = tbl.Totals;
            var gross = M(tot[2]); var disc = M(tot[3]); var tax = M(tot[4]); var net = M(tot[5]);
            var sumTax = M(d.Summary.First(k => k.Key == "Tax collected").Value);
            var voided = d.Summary.First(k => k.Key == "Voided bills").Value;
            var ok = tax == sumTax && net == gross - disc + tax && net == d.NetSales && voided == "1" && tbl.Columns[4].Header == "Tax (₱)";
            return (ok ? "" : "FAIL ") + $"gross {gross} disc {disc} tax {tax} net {net} summaryTax {sumTax} voided {voided}";
        });
        H.Try("L17", "SEC", "issuing a report still records number + hash + code internally", () =>
        {
            var d = ReportService.Build(ReportType.Transactions, DateTime.Today, DateTime.Today);
            ReportService.Issue(d, "Harness printer");
            var code = H.Str("SELECT verification_code FROM report_logs WHERE report_no=@n", "@n", d.ReportNo);
            return d.ReportNo.StartsWith("RPT-") && code?.Length == 10 ? d.ReportNo : "FAIL " + d.ReportNo + " " + code;
        });
        H.Try("L18", "FS", "Verify is gone from the code (no ReportService.Verify, no VerifyPage)", () =>
        {
            var asm = typeof(ReportService).Assembly;
            var gone = typeof(ReportService).GetMethod("Verify") == null && asm.GetType("LenSync.Modules.Reports.VerifyPage") == null &&
                       asm.GetType("LenSync.UI.Controls.VerifyResultCard") == null;
            return gone ? "removed" : "FAIL still present";
        });

        // ---- tax setting
        H.Try("L19", "FS", "Settings > Studio: tax rate loads, saves (audited) and rejects bad input", () =>
        {
            var info = StudioAdmin.LoadStudio();
            var loaded = info.TaxRateText;
            info.TaxRateText = "abc";
            var bad = StudioAdmin.SaveStudio(info, null, null);
            info.TaxRateText = "12.5";
            var good = StudioAdmin.SaveStudio(info, null, null);
            var stored = AppSettings.GetValue(AppSettings.TaxRate);
            var audit = H.Str("SELECT details FROM audit_logs WHERE action='STUDIO_UPDATE' ORDER BY id DESC LIMIT 1");
            info.TaxRateText = "6";
            StudioAdmin.SaveStudio(info, null, null);
            var ok = loaded == "6" && !bad.Ok && bad.Errors[0].Key == "taxRate" && good.Ok && stored == "12.50" && audit.Contains("tax rate 6% -> 12.5%");
            return (ok ? "" : "FAIL ") + $"loaded '{loaded}', bad -> {(bad.Ok ? "accepted" : bad.Errors[0].Value)}, stored '{stored}', audit '{audit}'";
        });

        // ---- #3 receipt size
        H.Try("L20", "FS", "receipt height follows content and never exceeds half letter", () =>
        {
            var full = Billing.LoadReceipt((int)H.Dec("SELECT MIN(id) FROM transactions"));
            var h1 = LenSync.Printing.InvoicePrinter.PageHeightFor(full);
            for (int i = 0; i < 11; i++) full.Lines.Add(new BillLine { Description = "A very long add-on description that should be clipped " + i, Qty = 999, UnitPrice = 99999m });
            full.DiscountAmount = 10m; full.DiscountReason = "Loyal"; full.DiscountType = "Fixed"; full.Status = "Voided"; full.VoidReason = "legacy"; full.VoidedAt = DateTime.Now;
            var h12 = LenSync.Printing.InvoicePrinter.PageHeightFor(full);
            return h1 < 450 && h12 <= 612 && h12 > h1 ? $"1 line {h1}pt, 12 lines+everything {h12}pt" : $"FAIL {h1} / {h12}";
        });

        // ---- Phase 8 (docs/REVISIONS-2026-12.md)
        H.Try("L21", "FS", "Approved only: Open and Billing lists hold only Approved bookings (not Pending/Paid/Voided/Cancelled)", () =>
        {
            var open = BookingAdmin.List(BookingFilter.Open); var bill = Billing.ListApproved();
            var bad = open.Concat(bill).Where(b => b.Status != BookingStatus.Approved).Select(b => b.BookingNo + ":" + b.Status).ToList();
            return bad.Count == 0 && bill.Count > 0 ? $"{open.Count} open, {bill.Count} to bill" : "FAIL " + string.Join(", ", bad);
        });
        H.Try("L22", "REL", "E-Payment on the bill needs a reference no. (GCash/Maya); Cash doesn't; e-wallet tendered = balance", () =>
        {
            var noRef = Billing.PaymentProblems("GCash", "", 1000m, 1000m);
            var mayaNoRef = Billing.PaymentProblems("Maya", "  ", 1000m, 1000m);
            var withRef = Billing.PaymentProblems("GCash", "GC12345678", 1000m, 1000m);
            var cash = Billing.PaymentProblems("Cash", "", 1000m, 1000m);
            var label = PaymentMethods.Label("GCash");
            return !noRef.Ok && !mayaNoRef.Ok && withRef.Ok && cash.Ok && label == "E-Payment (GCash)"
                ? noRef.Errors[0].Value + " | label " + label : $"FAIL noRef {noRef.Ok} maya {mayaNoRef.Ok} ref {withRef.Ok} cash {cash.Ok} label '{label}'";
        });
        H.Try("L23", "SEC", "add-ons removed: a new bill with an Addon line is refused (server check)", () =>
        {
            var b = Billing.ListApproved().First();
            var start = Billing.StartBill(b.Id);
            var lines = Billing.InitialLines(start.Booking);
            lines.Add(new BillLine { ItemType = ItemTypes.Addon, RefId = 1, Description = "Extra print", Qty = 1, UnitPrice = 100m });
            var t = Billing.Compute(lines, null, start.Booking.Downpayment, start.TaxRate);
            var r = Billing.CompleteSale(new SaleRequest { BookingId = b.Id, Lines = lines, PaymentMethod = "Cash", AmountTendered = t.BalanceDue, ExpectedBalance = t.BalanceDue });
            return !r.Ok ? r.Errors[0].Value : "FAIL an Addon line was billed";
        });
        H.Try("L24", "FS", "Other item suggestions: a completed Other line comes back in StartBill.PastExtras with its latest price", () =>
        {
            var b = Billing.ListApproved().First();
            var start = Billing.StartBill(b.Id);
            var lines = Billing.InitialLines(start.Booking);
            lines.Add(new BillLine { ItemType = ItemTypes.Other, Description = "Rush editing", Qty = 1, UnitPrice = 350m });
            var t = Billing.Compute(lines, null, start.Booking.Downpayment, start.TaxRate);
            var r = Billing.CompleteSale(new SaleRequest { BookingId = b.Id, Lines = lines, PaymentMethod = "Cash", AmountTendered = t.BalanceDue, ExpectedBalance = t.BalanceDue });
            if (!r.Ok) return "FAIL sale " + r.Errors[0].Value;
            var next = Billing.StartBill(Billing.ListApproved().First().Id);
            var hit = next.PastExtras.FirstOrDefault(x => x.Name == "Rush editing");
            return hit != null && hit.Price == 350m ? $"{next.PastExtras.Count} suggestions, Rush editing ₱350" : "FAIL " + string.Join(", ", next.PastExtras.Select(x => x.Name));
        });
        H.Try("L25", "FS", "receipt worst case (12 lines, package inclusions, discount, logo) fits half letter (unclamped)", () =>
        {
            var r = Billing.LoadReceipt((int)H.Dec("SELECT MIN(id) FROM transactions"));
            var pkgLine = r.Lines.First(l => l.ItemType == ItemTypes.Package);
            pkgLine.Inclusions = string.Join(", ", Enumerable.Repeat("1 hour session, 20 edited photos, 2 outfits, 8x10 print, online gallery", 3));
            for (int i = 0; i < 11; i++) r.Lines.Add(new BillLine { ItemType = ItemTypes.Other, Description = "Extra item with a long description " + i, Qty = 99, UnitPrice = 99999m });
            r.DiscountAmount = 10m; r.DiscountReason = "Loyal customer"; r.DiscountType = "Fixed";
            var logo = Path.Combine(Path.GetTempPath(), "lensync-test-logo.png");
            using (var bmp = new Bitmap(400, 200)) { using (var g = Graphics.FromImage(bmp)) g.Clear(Color.Black); bmp.Save(logo); }
            r.LogoPath = logo;
            float bottom;
            using (var bmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(bmp))
            {
                g.PageUnit = GraphicsUnit.Point;
                bottom = LenSync.Printing.InvoicePrinter.Render(g, r, 10000f);   // tall page: nothing is cut, so this is the real need
            }
            var withoutInc = Billing.LoadReceipt((int)H.Dec("SELECT MIN(id) FROM transactions"));
            var h1 = LenSync.Printing.InvoicePrinter.PageHeightFor(withoutInc);
            return bottom <= LenSync.Printing.InvoicePrinter.MaxPageHeightPt - 6 ? $"worst case ends at {bottom:0}pt of 612 (1 line: {h1}pt)" : $"FAIL content ends at {bottom:0}pt";
        });
        H.Try("L26", "FS", "report signatures follow the last table: short report = right after it on page 1; always inside the content area", () =>
        {
            var problems = new List<string>();
            var data = ReportService.Build(ReportTypes.All.First(), DateTime.Today.AddDays(-2), DateTime.Today);
            float shortY;
            using (var p = new LenSync.Printing.ReportPrinter(data)) { shortY = (float)H.Field(p, "_y"); if (p.PageCount != 1) problems.Add("short report pages " + p.PageCount); }
            if (shortY > 450) problems.Add($"short report signature at {shortY:0}pt (pinned to the bottom?)");
            // Grow the table row by row: the signature block (70pt) must always fit above the footer.
            const float contentBottom = 792f - 30f - 78f - 10f;
            var table = data.Tables.Last();
            int pagesSeen = 1;
            for (int n = 0; n < 90; n++)
            {
                table.AddRow(false, Enumerable.Repeat("x", table.Columns.Count).ToArray());
                using (var p = new LenSync.Printing.ReportPrinter(data))
                {
                    var y = (float)H.Field(p, "_y");
                    if (y + 6 + 70 > contentBottom + 0.5f) problems.Add($"{n} rows: signature at {y:0} overflows");
                    pagesSeen = Math.Max(pagesSeen, p.PageCount);
                }
            }
            return problems.Count == 0 && pagesSeen >= 2 ? $"short report: signature at {shortY + 6:0}pt; up to {pagesSeen} pages ok" : "FAIL " + string.Join("; ", problems.Take(3));
        });

        // ---- 2026-12-22 review: fixes and additions
        H.Try("L30", "REL", "reset code: when the email can't be sent, trying again isn't refused with 'a code was just sent'", () =>
        {
            Db.Execute("UPDATE users SET email='admin@example.com' WHERE id=@id", Db.P("@id", adminId));
            Db.Execute("DELETE FROM password_resets WHERE user_id=@id", Db.P("@id", adminId));   // L96 stored one
            AppSettings.SetValue(AppSettings.SmtpHost, "127.0.0.1"); AppSettings.SetValue(AppSettings.SmtpPort, "1");
            AppSettings.SetValue(AppSettings.SmtpUser, "studio@example.com"); AppSettings.SetSecret(AppSettings.SmtpPassword, "not-a-real-one");
            try
            {
                var a = Auth.RequestResetCode("admin", "admin@example.com");
                var b = Auth.RequestResetCode("admin", "admin@example.com");
                var dead = PasswordResetRepository.GetLatestUnused(adminId) == null;
                // A code that was really sent still makes the next request wait.
                PasswordResetRepository.Create(adminId, Passwords.HashResetCode("112233"), Passwords.ResetCodeMinutes);
                var c = Auth.RequestResetCode("admin", "admin@example.com");
                var ok = !a.Ok && !b.Ok && a.Message.Contains("could not be sent") && b.Message == a.Message && dead && !c.Ok && c.Message.Contains("just sent");
                return (ok ? "" : "FAIL ") + $"1: {a.Message} | 2: {b.Message} | after a sent one: {c.Message}";
            }
            finally
            {
                Db.Execute("UPDATE settings SET setting_value='' WHERE setting_key IN ('smtp_user','smtp_password')");
                Db.Execute("DELETE FROM password_resets WHERE user_id=@id", Db.P("@id", adminId));
            }
        });
        H.Try("L31", "REL", "studio settings save all or nothing: a failure on the way keeps the old name, logo file and settings", () =>
        {
            var before = StudioAdmin.LoadStudio();
            var pic = Path.Combine(Path.GetTempPath(), "lensync-test-logo2.png");
            using (var bmp = new Bitmap(120, 80)) { using (var g = Graphics.FromImage(bmp)) g.Clear(Color.Navy); bmp.Save(pic); }
            var info = StudioAdmin.LoadStudio();
            if (!StudioAdmin.SaveStudio(info, pic, null).Ok) return "FAIL first logo not saved";
            var logo1 = StudioAdmin.LoadStudio().LogoPath;
            var files = Directory.GetFiles(StudioAdmin.BrandingFolder).Length;
            var threw = false;
            Db.Execute("RENAME TABLE audit_logs TO audit_logs_away");   // the last write of the save fails
            try { info.BusinessName = "Half Saved Studio"; StudioAdmin.SaveStudio(info, pic, null); }
            catch (Exception) { threw = true; }
            finally { Db.Execute("RENAME TABLE audit_logs_away TO audit_logs"); }
            var after = StudioAdmin.LoadStudio();
            var kept = threw && after.BusinessName == before.BusinessName && after.LogoPath == logo1 && File.Exists(logo1) && Directory.GetFiles(StudioAdmin.BrandingFolder).Length == files;
            // Replacing works again and removes the old file; then put things back.
            info.BusinessName = before.BusinessName;
            var replaced = StudioAdmin.SaveStudio(info, pic, null).Ok; var logo2 = StudioAdmin.LoadStudio().LogoPath;
            var swapped = replaced && logo2 != logo1 && File.Exists(logo2) && !File.Exists(logo1);
            StudioAdmin.SaveStudio(info, "", null);
            return kept && swapped && !File.Exists(logo2) ? "kept " + before.BusinessName : $"FAIL threw {threw} name '{after.BusinessName}' kept {kept} swapped {swapped}";
        });
        H.Try("L32", "REL", "walk-in skips a booking number the booking system already used", () =>
        {
            var year = DateTime.Now.Year;
            var last = (int)H.Dec("SELECT last_no FROM doc_sequences WHERE doc_type='BK' AND seq_year=@y", "@y", year);
            var pk = BookingAdmin.ActivePackages()[0].Id;
            Db.Execute("INSERT INTO bookings (booking_no, customer_name, package_id, schedule_at, status) VALUES (@n, 'From Booking System', @p, NOW(), 'Pending')",
                Db.P("@n", $"BK-{year}-{last + 1:0000}"), Db.P("@p", pk));
            var r = BookingAdmin.CreateWalkIn("Number Skipper", "0917 555 0102", pk);
            if (!r.Ok) return "FAIL " + r.Errors[0].Value;
            var no = H.Str("SELECT booking_no FROM bookings WHERE id=@id", "@id", (int)r.Value);
            Db.Execute("DELETE FROM bookings WHERE customer_name IN ('From Booking System', 'Number Skipper')");
            return no == $"BK-{year}-{last + 2:0000}" ? no : "FAIL " + no;
        });
        H.Try("L33", "SEC", "an e-wallet reference already on a receipt or downpayment is refused until confirmed, and the reuse is audited", () =>
        {
            var pk = BookingAdmin.ActivePackages()[0];
            var one = (int)BookingAdmin.CreateWalkIn("Reuse One", "0917 555 0103", pk.Id).Value;
            var two = (int)BookingAdmin.CreateWalkIn("Reuse Two", "0917 555 0104", pk.Id).Value;
            var sale = Bill(BookingAdmin.List(BookingFilter.All).First(x => x.Id == one), method: "GCash");
            var used = "GC-BILL-" + one.ToString("0000");
            var req = new DownpaymentRequest { BookingId = two, Amount = 100m, Method = "GCash", ReferenceNo = used.ToLowerInvariant() };
            var no = BookingAdmin.RecordDownpayment(req);
            var saved = H.Dec("SELECT downpayment FROM bookings WHERE id=@id", "@id", two);
            var maya = H.Str("SELECT IF(COUNT(*)=0,'','x') FROM transactions WHERE payment_method='Maya' AND reference_no=@r", "@r", used);
            req.AllowReusedReference = true;
            var yes = BookingAdmin.RecordDownpayment(req);
            var audit = H.Str("SELECT details FROM audit_logs WHERE action='DOWNPAYMENT' AND entity_id=@id ORDER BY id DESC LIMIT 1", "@id", two);
            // The balance of the same booking, paid with that number again, is stopped too.
            var start = Billing.StartBill(two); var lines = Billing.InitialLines(start.Booking);
            var t = Billing.Compute(lines, null, start.Booking.Downpayment, start.TaxRate);
            var again = Billing.CompleteSale(new SaleRequest { BookingId = two, Lines = lines, PaymentMethod = "GCash", ReferenceNo = used, AmountTendered = t.BalanceDue, ExpectedBalance = t.BalanceDue });
            var found = Billing.ListSales(SalesRange.All, used).Count;
            Billing.VoidBill(two, "Regression clean-up");
            var ok = sale.Ok && !no.Ok && no.Errors[0].Key == BookingAdmin.ReusedReferenceKey && no.Errors[0].Value.Contains("receipt AR-") && saved == 0m &&
                     yes.Ok && audit.Contains("already used on receipt") && !again.Ok && again.Errors[0].Key == BookingAdmin.ReusedReferenceKey && found == 1 && maya == "";
            return (ok ? "" : "FAIL ") + $"{(no.Ok ? "OK?!" : no.Errors[0].Value)} | audit: {audit} | balance: {(again.Ok ? "OK?!" : again.Errors[0].Key)} | sales found by ref: {found}";
        });
        H.Try("L34", "FS", "a search reaches bookings older than the 1,000 a list loads; % and _ are plain text", () =>
        {
            var values = string.Join(",", Enumerable.Range(1, 1005).Select(i => $"('OLD-{i:0000}','Old Client {i:0000}','2019-01-01' + INTERVAL {i} DAY,'Cancelled')"));
            Db.Execute("INSERT INTO bookings (booking_no, customer_name, schedule_at, status) VALUES " + values);
            try
            {
                var list = BookingAdmin.List(BookingFilter.Cancelled);
                var missing = list.All(b => b.BookingNo != "OLD-0001");
                var hit = BookingAdmin.List(BookingFilter.Cancelled, "client 0001");
                var wild = BookingAdmin.List(BookingFilter.Cancelled, "%").Count + BookingAdmin.List(BookingFilter.Cancelled, "Old_Client").Count;
                return list.Count == BookingAdmin.ListLimit && missing && hit.Count == 1 && hit[0].BookingNo == "OLD-0001" && wild == 0
                    ? $"{list.Count} loaded, search found {hit[0].BookingNo}" : $"FAIL loaded {list.Count} missing {missing} hits {hit.Count} wild {wild}";
            }
            finally { Db.Execute("DELETE FROM bookings WHERE booking_no LIKE 'OLD-%'"); }
        });

        H.Try("L35", "FS", "Downpayments report: open, billed, voided and cancelled bookings all count on the day received; Pending stays out", () =>
        {
            decimal M(string s) => decimal.Parse(s.Replace("₱", "").Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture);
            ReportData Today() => ReportService.Build(ReportType.Downpayments, DateTime.Today, DateTime.Today);
            decimal Now(ReportData d, string row) => M(d.Tables[1].Rows.First(x => x[0] == row)[2]);
            var before = Today();
            var pk = BookingAdmin.ActivePackages()[0];
            int Paid(string name, decimal dp)
            {
                var id = (int)BookingAdmin.CreateWalkIn(name, "0917 555 0110", pk.Id).Value;
                var r = BookingAdmin.RecordDownpayment(new DownpaymentRequest { BookingId = id, Amount = dp, Method = "Cash" });
                if (!r.Ok) throw new Exception(r.Errors[0].Value);
                return id;
            }
            var open = Paid("Dp Open", 101m); var billed = Paid("Dp Billed", 102m); var voided = Paid("Dp Voided", 103m); var cancelled = Paid("Dp Cancelled", 104m);
            var pending = Paid("Dp Pending", 105m); var earlier = Paid("Dp Earlier", 106m);
            if (!Bill(BookingAdmin.List(BookingFilter.All).First(x => x.Id == billed)).Ok) return "FAIL bill";
            Billing.VoidBill(voided, "Regression");
            Db.Execute("UPDATE bookings SET status='Cancelled', closed_reason='Regression', closed_at=NOW() WHERE id=@id", Db.P("@id", cancelled));
            Db.Execute("UPDATE bookings SET status='Pending' WHERE id=@id", Db.P("@id", pending));
            Db.Execute("UPDATE bookings SET downpayment_at = NOW() - INTERVAL 3 DAY WHERE id=@id", Db.P("@id", earlier));
            var d = Today();
            var receipt = H.Str("SELECT receipt_no FROM transactions WHERE booking_id=@id", "@id", billed);
            var names = d.Tables[0].Rows.Select(x => x[2]).ToList();
            var deltas = new[] { "Not billed yet", "On a receipt", "Voided", "Cancelled" }.Select(x => Now(d, x) - Now(before, x)).ToArray();
            var ok = d.NetSales - before.NetSales == 410m && deltas.SequenceEqual(new[] { 101m, 102m, 103m, 104m }) &&
                     M(d.Summary.First(k => k.Key == "Received").Value) == d.NetSales && d.Tables[1].Rows.Sum(x => M(x[2])) == d.NetSales &&
                     !names.Contains("Dp Pending") && !names.Contains("Dp Earlier") && d.Tables[0].Rows.First(x => x[2] == "Dp Billed")[6] == receipt;
            ReportService.Issue(d, "Harness printer");
            using (var p = new LenSync.Printing.ReportPrinter(d)) using (var bmp = p.RenderPreview(0, 1100)) bmp.Save(Path.Combine(H.Out, "report-downpayments.png"));
            var logged = H.Dec("SELECT total_amount FROM report_logs WHERE report_no=@n AND report_type='DOWNPAYMENTS'", "@n", d.ReportNo);
            var empty = ReportService.Build(ReportType.Downpayments, new DateTime(2001, 1, 1), new DateTime(2001, 1, 2));
            using (var p = new LenSync.Printing.ReportPrinter(empty)) ok &= p.PageCount == 1 && empty.NetSales == 0m && empty.Tables[0].EmptyText.Contains("No downpayments");
            Db.Execute("DELETE FROM bookings WHERE id=@id", Db.P("@id", pending));
            Db.Execute("UPDATE bookings SET status='Voided', closed_reason='Regression', closed_at=NOW() WHERE id IN (@a, @b)", Db.P("@a", open), Db.P("@b", earlier));
            return (ok && logged == d.NetSales ? "" : "FAIL ") + $"received +{d.NetSales - before.NetSales}, now {string.Join("/", deltas)}, logged {logged}, {receipt}";
        });
        H.Try("L36", "SEC", "reactivating a deactivated Admin needs the approval, like giving the role; other accounts don't", () =>
        {
            var id = (int)H.Dec("SELECT id FROM users WHERE username='admin.two'");
            var desk = (int)H.Dec("SELECT id FROM users WHERE username='promote.too'");
            bool Active(int u) => H.Dec("SELECT is_active FROM users WHERE id=@id", "@id", u) == 1m;
            var no = UserAdmin.SetActive(id, true);
            var stayed = !Active(id);
            PasswordResetRepository.Create(adminId, Passwords.HashResetCode("730155"), Passwords.ResetCodeMinutes, PasswordResetRepository.PurposeAdminGrant);
            var wrong = UserAdmin.SetActive(id, true, new AdminApproval { Code = "000000" });
            var yes = UserAdmin.SetActive(id, true, new AdminApproval { Code = "730155" });
            var on = Active(id);
            var audits = H.Dec("SELECT COUNT(*) FROM audit_logs WHERE action='ADMIN_APPROVED' AND entity_id=@id", "@id", id);
            var off = UserAdmin.SetActive(id, false);
            var again = UserAdmin.SetActive(id, true, new AdminApproval { Code = "730155" });
            var plain = UserAdmin.SetActive(desk, true); var deskOn = Active(desk); UserAdmin.SetActive(desk, false);
            var ok = !no.Ok && no.Errors[0].Key == UserAdmin.ApprovalField && stayed && !wrong.Ok && yes.Ok && on && audits == 2m && off.Ok && !again.Ok && !Active(id) && plain.Ok && deskOn;
            return (ok ? "" : "FAIL ") + $"without: {(no.Ok ? "OK?!" : no.Errors[0].Value)} | code: {yes.Ok} | same code again: {again.Ok} | audits {audits} | cashier: {plain.Ok}";
        });
        H.Try("L37", "SEC", "permission changes reach a session that is already open; a deactivated account keeps nothing", () =>
        {
            var cashierRole = UserAdmin.ListRoles().First(r => r.Name == "Cashier");
            var same = Auth.ApplyAccess(Auth.ReadAccess(adminId));
            AccessChange down, off, back; bool refused = false, roleShown, nothing;
            try
            {
                Db.Execute("UPDATE users SET role_id=@r WHERE id=@id", Db.P("@r", cashierRole.Id), Db.P("@id", adminId));
                down = Auth.ApplyAccess(Auth.ReadAccess(adminId));
                roleShown = Session.CurrentUser.RoleName == "Cashier" && Session.HasPermission(Permissions.AddService) && !Session.HasPermission(Permissions.Settings);
                try { UserAdmin.ListUsers(); } catch (UnauthorizedAccessException) { refused = true; }
                Db.Execute("UPDATE users SET is_active=0 WHERE id=@id", Db.P("@id", adminId));
                off = Auth.ApplyAccess(Auth.ReadAccess(adminId));
                nothing = !Session.HasPermission(Permissions.AddService) && !Session.HasPermission(Permissions.Dashboard);
            }
            finally { Db.Execute("UPDATE users SET role_id=@r, is_active=1 WHERE id=@id", Db.P("@r", adminRole.Id), Db.P("@id", adminId)); }
            var other = Auth.ApplyAccess(new AccountAccess { UserId = adminId + 1 });
            back = Auth.ApplyAccess(Auth.ReadAccess(adminId));
            var ok = same == AccessChange.None && down == AccessChange.Permissions && roleShown && refused && off == AccessChange.Deactivated && nothing &&
                     other == AccessChange.None && back == AccessChange.Permissions && Session.HasPermission(Permissions.Settings);
            return (ok ? "" : "FAIL ") + $"same {same}, role {down}, refused {refused}, deactivated {off}, back {back}";
        });

        // ---- data for the UI part: one booking per flow, created here so the flows never depend on each other
        var pkg = BookingAdmin.ActivePackages().First(p => p.Name == "Family Portrait");
        // Approved bookings arrive from the booking system; here they are made as walk-ins (+ a downpayment).
        int Make(string name, bool downpaid)
        {
            var r = BookingAdmin.CreateWalkIn(name, "0917 555 0101", pkg.Id);
            if (!r.Ok) throw new Exception("seed booking: " + r.Errors[0].Value);
            if (downpaid)
            {
                var d = BookingAdmin.RecordDownpayment(new DownpaymentRequest { BookingId = (int)r.Value, Amount = 500m, Method = "Cash" });
                if (!d.Ok) throw new Exception("seed downpayment: " + d.Errors[0].Value);
            }
            return (int)r.Value;
        }
        // Realistic names: these screenshots are reused in the user manual (docs\).
        idDownpayUi = Make("Carla Domingo", false);
        idVoidTab = Make("Paolo Mendoza", true);
        idVoidDialog = Make("Andrea Reyes", true);
        idPay = Make("Jose Ramirez", true);
        idReuse = Make("Liza Fernandez", false);
    }

    static int PendingId(string suffix) =>
        Convert.ToInt32(Db.Query("SELECT id FROM bookings WHERE booking_no LIKE @n", Db.P("@n", "%-" + suffix)).Rows[0][0]);

    static int idDownpayUi, idVoidTab, idVoidDialog, idPay, idReuse;

    static bool SelectId(LsGrid g, int id, string what)
    {
        g.SelectWhere(o => ((Booking)o).Id == id);
        var ok = (g.SelectedItem as Booking)?.Id == id;
        if (!ok) H.Check("SEL", "-", "harness could not select " + what, false);
        return ok;
    }

    static string NameOf(Control page, Control c)
    {
        for (var t = page.GetType(); t != null; t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                if (ReferenceEquals(f.GetValue(page), c)) return f.Name;
        return c.GetType().Name + (string.IsNullOrEmpty(c.Text) ? "" : "'" + c.Text + "'");
    }

    /// <summary>Visible child controls of a page that overlap each other or stick out of the page.</summary>
    static List<string> LayoutProblems(Control page)
    {
        var cs = page.Controls.Cast<Control>().Where(c => c.Visible && c.Width > 0 && c.Height > 0 && !(c is Label l && l.Text.Length == 0)).ToList();
        var probs = new List<string>();
        for (int i = 0; i < cs.Count; i++)
        {
            for (int j = i + 1; j < cs.Count; j++)
                if (cs[i].Bounds.IntersectsWith(cs[j].Bounds)) probs.Add($"{NameOf(page, cs[i])} overlaps {NameOf(page, cs[j])}");
            var b = cs[i].Bounds;
            if (b.Left < 0 || b.Top < 0 || b.Right > page.ClientSize.Width + 1 || b.Bottom > page.ClientSize.Height + 1)
                probs.Add($"{NameOf(page, cs[i])} outside the page ({b} in {page.ClientSize})");
        }
        foreach (var g in H.Tree(page).OfType<LsGrid>().Where(x => x.Visible)) probs.AddRange(GridProblems(page, g));
        return probs;
    }

    /// <summary>Columns squeezed below their header text, and status pills that don't fit their column.</summary>
    static List<string> GridProblems(Control page, LsGrid g)
    {
        var probs = new List<string>();
        var statusCols = (HashSet<string>)H.Field(g, "_statusColumns");
        var name = NameOf(page, g);
        foreach (DataGridViewColumn c in g.Columns)
        {
            if (!c.Visible) continue;
            var header = TextRenderer.MeasureText(c.HeaderText, g.ColumnHeadersDefaultCellStyle.Font ?? g.Font).Width;
            if (c.Width < Math.Min(header, LenSync.UI.Theme.Dpi(60))) probs.Add($"{name}.{c.Name} is {c.Width}px, narrower than its header '{c.HeaderText}' ({header}px)");
            if (!statusCols.Contains(c.Name)) continue;
            foreach (DataGridViewRow r in g.Rows)
            {
                var text = Convert.ToString(r.Cells[c.Index].Value);
                var pill = TextRenderer.MeasureText(text, LenSync.UI.Theme.LabelBold).Width + LenSync.UI.Theme.Dpi(14) + LenSync.UI.Theme.Dpi(12);
                if (pill > c.Width) { probs.Add($"{name}.{c.Name}: pill '{text}' ({pill}px) is cut off in {c.Width}px"); break; }
            }
        }
        if (g.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).Sum(c => c.Width) > g.ClientSize.Width + 2)
            probs.Add($"{name}: columns are wider than the grid (horizontal clipping)");
        return probs;
    }

    static async Task LayoutSweep(string size)
    {
        var pages = new (string key, int tab, string name)[]
        {
            (Permissions.AddService, 0, "Bookings"), (Permissions.AddService, 1, "Billing"), (Permissions.AddService, 2, "Sales"),
            (Permissions.Reports, 0, "Create report"), (Permissions.Reports, 1, "History"),
            (Permissions.Settings, 0, "Users"), (Permissions.Settings, 1, "Roles"), (Permissions.Settings, 2, "Packages"),
            (Permissions.Settings, 3, "Studio"), (Permissions.Settings, 4, "Email"),
        };
        foreach (var p in pages)
        {
            var page = await OpenPage<ModulePage>(p.key, p.tab);
            if (p.name == "Create report") { await WaitFor(() => H.Field(page, "_data") != null, 8000); await Wait(300); }
            H.Snap(main, $"sweep-{size}-{p.name.Replace(' ', '-').ToLower()}");
            var probs = page == null ? new List<string> { "page not found" } : LayoutProblems(page);
            H.Check($"LAY-{size}-{p.name}", "USA", $"{p.name} at {size}: nothing overlaps or sticks out", probs.Count == 0, string.Join("; ", probs));
        }
        ((IModuleHost)main).OpenModule(Permissions.Dashboard, 0);
        await Wait(1500);
        var dash = H.Tree(main).OfType<DashboardView>().First();
        H.Snap(main, $"sweep-{size}-dashboard");
        var dprobs = LayoutProblems(dash);
        H.Check($"LAY-{size}-Dashboard", "USA", $"Dashboard at {size}: nothing overlaps or sticks out", dprobs.Count == 0, string.Join("; ", dprobs));
    }

    // =============================================================================================== UI (admin)
    static Form main;

    static async Task<T> OpenPage<T>(string key, int tab) where T : Control
    {
        ((IModuleHost)main).OpenModule(key, tab);
        await Wait(700);
        var view = H.Field<Control>(main, "_current");
        if (view is TabbedView tv) { tv.SelectTab(tab); await Wait(900); }
        return H.Tree(main).OfType<T>().FirstOrDefault(c => c.Visible);
    }

    static async Task Ui()
    {
        main = new MainForm();
        main.WindowState = FormWindowState.Normal;
        main.StartPosition = FormStartPosition.Manual;
        main.Location = new Point(-3000, 40);
        main.Size = new Size(1032, 594);
        main.Show();
        main.WindowState = FormWindowState.Normal;
        main.Size = new Size(1032, 594);
        await Wait(1500);
        Console.WriteLine($"DPI scale {LenSync.UI.Theme.DpiScale}, main {main.Width}x{main.Height}");

        // ---- Dashboard (#6, #8)
        var dash = H.Tree(main).OfType<DashboardView>().FirstOrDefault();
        await WaitFor(() => H.Field(dash, "_snap") != null);
        H.Try("U01", "USA", "dashboard shows 3 tiles: Today's revenue, Shoots today, Balance", () =>
        {
            var tiles = H.Tree(dash).OfType<StatTile>().Where(t => t.Visible).Select(t => t.Text).ToList();
            H.Snap(main, "ui-dashboard-daily");
            return tiles.SequenceEqual(new[] { "Today's revenue", "Shoots today", "Balance" }) ? string.Join(", ", tiles) : "FAIL " + string.Join(", ", tiles);
        });
        H.Try("U01b", "FS", "Balance tile shows Σ(package price − downpayment) of Approved bookings and the booking count", () =>
        {
            var expect = LenSync.Data.DashboardRepository.OpenBalance();
            var tile = H.Tree(dash).OfType<StatTile>().First(t => t.Text == "Balance");
            var value = (decimal)H.Field(tile, "_value");
            return value == expect.Item2 && tile.Note.StartsWith(expect.Item1.ToString())
                ? $"₱{value:#,##0.00} · {tile.Note}" : $"FAIL tile {value} '{tile.Note}' expected {expect.Item2} / {expect.Item1}";
        });
        var period = H.Field<LsSelect>(dash, "_period");
        foreach (var (i, name, bars) in new[] { (1, "Weekly", 8), (2, "Monthly", 6), (0, "Daily", 7) })
        {
            period.SelectedIndex = i;
            await WaitFor(() => ((DashboardSnapshot)H.Field(dash, "_snap")).Period.ToString() == name);
            await Wait(400);
            H.Try("U02" + name[0], "USA", $"dashboard filter {name} -> {bars} bars and the matching title", () =>
            {
                var snap = (DashboardSnapshot)H.Field(dash, "_snap");
                var chart = H.Field<SalesChart>(dash, "_chart");
                var chartBars = ((System.Collections.IList)H.Field(chart, "_bars")).Count;
                H.Snap(main, "ui-dashboard-" + name.ToLower());
                var sel = period.Bounds; var card = (Rectangle)H.Field(dash, "_chartCard");
                var inHeader = card.Contains(sel) && sel.Bottom <= card.Top + LenSync.UI.Theme.Dpi(48);
                return snap.Period.ToString() == name && chartBars == bars && inHeader ? $"{chartBars} bars, select in card header" : $"FAIL period {snap.Period} bars {chartBars} inHeader {inHeader}";
            });
        }

        // ---- Bookings (billing-only: Open / Fully paid / Voided / Cancelled / All)
        var bookings = await OpenPage<BookingsPage>(Permissions.AddService, 0);
        var filter = H.Field<LsChoice>(bookings, "_filter");
        var grid = H.Field<LsGrid>(bookings, "_grid");
        foreach (var (idx, name) in new[] { (3, "Cancelled"), (2, "Voided"), (1, "Fully paid"), (0, "Open") })
        {
            filter.SelectedIndex = idx;
            await Wait(900);
            H.Try("U03" + name[0], "USA", $"Bookings > {name}: {(idx >= 2 ? "reason column shows the reason" : "payment columns, no reason")}", () =>
            {
                H.Snap(main, "ui-bookings-" + name.Replace(' ', '-').ToLower());
                var reasonVisible = grid.Columns["reason"].Visible;
                var probs = GridProblems(bookings, grid);
                if (probs.Count > 0) return "FAIL " + string.Join("; ", probs);
                if (idx < 2) return !reasonVisible && grid.Columns["dp"].Visible ? $"{grid.Rows.Count} rows" : "FAIL reason column shown";
                var cells = grid.Rows.Cast<DataGridViewRow>().Select(r => Convert.ToString(r.Cells["reason"].Value)).ToList();
                return reasonVisible && !grid.Columns["dp"].Visible && cells.Count > 0 && cells.All(c => c.Length > 1 && c != "—")
                    ? string.Join(" | ", cells) : $"FAIL visible {reasonVisible} cells {string.Join("|", cells)}";
            });
        }
        H.Try("U04", "USA", "Bookings: 5 filters; no New/Edit/Cancel/Shoot done; Bill now / Downpayment / History fit", () =>
        {
            var items = (System.Collections.IList)H.Field(filter, "_items");
            var labels = items.Cast<object>().Select(o => o.ToString()).ToList();
            var texts = H.Tree(bookings).OfType<LsButton>().Where(b => b.Visible).Select(b => b.Text).ToList();
            var old = texts.Where(t => t.Contains("New booking") || t == "Edit" || t.Contains("Cancel booking") || t.Contains("Shoot done")).ToList();
            var buttons = new[] { "_btnBill", "_btnDp", "_btnHistory" }.Select(n => H.Field<Control>(bookings, n).Bounds);
            var fits = filter.Right <= bookings.ClientSize.Width && !buttons.Any(b => b.IntersectsWith(filter.Bounds));
            return labels.SequenceEqual(new[] { "Open", "Fully paid", "Voided", "Cancelled", "All" }) && old.Count == 0 && fits
                ? string.Join("/", labels) + " | " + string.Join(", ", texts) : $"FAIL {string.Join("/", labels)} old {string.Join(",", old)} fits {fits}";
        });
        H.Try("U04b", "USA", "Paid via column sits between Downpaid and Status: 'GCash · Ref ...', 'Cash' or '—'", () =>
        {
            var order = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Name != "reason" && c.Name != "package").OrderBy(c => c.DisplayIndex).Select(c => c.Name).ToList();
            var vals = grid.Rows.Cast<DataGridViewRow>().Select(r => Convert.ToString(r.Cells["paidvia"].Value)).Distinct().ToList();
            var at = order.IndexOf("paidvia");
            var ok = at > 0 && order[at - 1] == "dp" && order[at + 1] == "status" && vals.Contains("—") && vals.Contains("Cash") && vals.Any(v => v.StartsWith("GCash · Ref "));
            return (ok ? "" : "FAIL ") + string.Join(",", order) + " | " + string.Join(" / ", vals);
        });
        // Record downpayment through the UI (E-Payment -> Maya + ref, confirm).
        filter.SelectedIndex = 0; await Wait(900);
        SelectId(grid, idDownpayUi, "downpayment booking");
        var dpTarget = (Booking)grid.SelectedItem;
        bot.Expect("downpayment dialog", f =>
        {
            if (f.GetType().Name != "DownpaymentDialog") return false;
            H.Field<Control>(f, "_txtAmount").Text = "999999";   // more than the package price -> inline error first
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        bot.Expect("downpayment dialog: fix and pay by Maya", f =>
        {
            if (f.GetType().Name != "DownpaymentDialog") return false;
            H.Check("U05", "USA", "downpayment over the package price stays open with an inline error", LenSync.UI.Dialogs.Validator.HasErrors(H.Field<Control>(f, "Body")), "amount text '" + H.Field<Control>(f, "_txtAmount").Text + "'");
            H.Field<Control>(f, "_txtAmount").Text = "1000.00";
            H.Field<LsChoice>(f, "_method").SelectedIndex = 1;
            H.Field<LsChoice>(f, "_provider").SelectedIndex = 1;
            H.Field<Control>(f, "_txtRef").Text = "MY1234567890";
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        // Snapshot the form behind the confirm, after the E-Payment fields finished animating in.
        bot.Expect("confirm downpayment", Bot.Message("Record downpayment", true, _ =>
            H.Snap(Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "DownpaymentDialog"), "ui-downpayment-dialog")));
        H.Click(H.Field<Control>(bookings, "_btnDp"));
        await WaitFor(() => bot.Pending == 0, 10000); await Wait(1200);
        H.Try("U06", "FS", "downpayment through the UI is saved (Maya + ref) and the row shows Downpaid", () =>
        {
            var row = Db.Query("SELECT downpayment, downpayment_method, downpayment_ref FROM bookings WHERE id=@id", Db.P("@id", dpTarget.Id)).Rows[0];
            var shown = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => ((Booking)r.Tag).Id == dpTarget.Id);
            var status = shown == null ? "(not listed)" : Convert.ToString(shown.Cells["status"].Value);
            var ok = (decimal)row["downpayment"] == 1000m && (string)row["downpayment_method"] == "Maya" && (string)row["downpayment_ref"] == "MY1234567890" && status == "Downpaid";
            return (ok ? "" : "FAIL ") + $"{row["downpayment"]} {row["downpayment_method"]} {row["downpayment_ref"]}; row {status}";
        });
        // The same Maya number on another booking: "Check the number" keeps the card open, "Record anyway" saves.
        SelectId(grid, idReuse, "reused reference booking");
        bot.Expect("second downpayment, same ref", f =>
        {
            if (f.GetType().Name != "DownpaymentDialog") return false;
            H.Field<Control>(f, "_txtAmount").Text = "500.00";
            H.Field<LsChoice>(f, "_method").SelectedIndex = 1;
            H.Field<LsChoice>(f, "_provider").SelectedIndex = 1;
            H.Field<Control>(f, "_txtRef").Text = "MY1234567890";
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        bot.Expect("confirm second downpayment", Bot.Message("Record downpayment", true));
        bot.Expect("reuse warning: check the number", Bot.Message("Reference number already used", false, f => H.Snap(f, "ui-reused-reference")));
        bot.Expect("card still open: send it again", f =>
        {
            // Wait until the warning has faded out: it blocks the card for a user, but not for a posted click.
            if (f.GetType().Name != "DownpaymentDialog" || Application.OpenForms.Cast<Form>().Any(x => x.GetType().Name == "LsDialogWindow")) return false;
            H.Check("U06b", "USA", "reused reference: 'Check the number' keeps the card open and saves nothing",
                H.Dec("SELECT downpayment FROM bookings WHERE id=@id", "@id", idReuse) == 0m, "ref '" + H.Field<Control>(f, "_txtRef").Text + "' still there");
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        bot.Expect("confirm again", Bot.Message("Record downpayment", true));
        bot.Expect("reuse warning: record anyway", Bot.Message("Reference number already used", true));
        H.Click(H.Field<Control>(bookings, "_btnDp"));
        await WaitFor(() => bot.Pending == 0, 20000); await Wait(1200);
        H.Check("U06c", "FS", "reused reference: 'Record anyway' saves it", bot.Pending == 0 && H.Dec("SELECT downpayment FROM bookings WHERE id=@id", "@id", idReuse) == 500m, $"{bot.Pending} steps left");
        // History: click the status pill.
        filter.SelectedIndex = 4; await Wait(900);
        grid.SelectWhere(o => ((Booking)o).BookingNo.EndsWith("0001"));
        bot.Expect("history dialog", f =>
        {
            if (f.GetType().Name != "BookingHistoryDialog") return false;
            H.Snap(f, "ui-history-dialog");
            var body = H.Field<Control>(f, "Body");
            var tl = body.Controls.Cast<Control>().First();
            H.Check("U07", "USA", "status pill click opens the history timeline (3 steps fit without clipping)",
                tl.AccessibleDescription.Contains("Final payment") && tl.Height <= body.Height + 1 && tl.Width <= body.ClientSize.Width,
                tl.AccessibleDescription);
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        var statusCell = grid.CurrentRow.Cells["status"];
        typeof(DataGridView).GetMethod("OnCellClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(grid, new object[] { new DataGridViewCellEventArgs(statusCell.ColumnIndex, statusCell.RowIndex) });
        await WaitFor(() => bot.Pending == 0, 8000); await Wait(800);

        // ---- Billing tab (#4)
        var billing = await OpenPage<BillingPage>(Permissions.AddService, 1);
        var bGrid = H.Field<LsGrid>(billing, "_grid");
        var btnVoid = H.Field<LsButton>(billing, "_btnVoid");
        H.Try("U08", "USA", "Billing tab shows Void bill (admin) next to Bill this booking", () =>
        {
            H.Snap(main, "ui-billing");
            var bill = H.Field<LsButton>(billing, "_btnBill");
            return btnVoid.Visible && btnVoid.Top == bill.Top && btnVoid.Right < bill.Left ? $"{bGrid.Rows.Count} unpaid" : $"FAIL visible {btnVoid.Visible}";
        });
        // Walk-in bill: form -> bill opens right away (closed here without paying: the walk-in stays to bill later).
        var walkInsBefore = H.Dec("SELECT COUNT(*) FROM bookings WHERE source='Walk-in'");
        bot.Expect("walk-in dialog", f =>
        {
            if (f.GetType().Name != "WalkInDialog") return false;
            H.Field<Control>(f, "_txtName").Text = "Rhea Santiago";
            H.Field<Control>(f, "_txtContact").Text = "0918 765 4321";
            H.Field<LsSelect>(f, "_package").SelectedIndex = 0;
            H.Snap(f, "ui-walkin-dialog");
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        bot.Expect("bill opens for the walk-in", f =>
        {
            if (f.GetType().Name != "BillingDialog") return false;
            H.Snap(f, "ui-walkin-bill");
            H.Check("U08b", "FS", "Walk-in bill opens the bill for the new walk-in", f.Text.StartsWith("BK-"), f.Text);
            H.ClickLater(H.Field<Control>(f, "SecondaryButton"));
            return true;
        });
        H.Click(H.Field<LsButton>(billing, "_btnWalkIn"));
        await WaitFor(() => bot.Pending == 0, 10000); await Wait(1200);
        H.Try("U08c", "FS", "the walk-in is saved (Approved, Walk-in) and listed in Billing", () =>
        {
            var after = H.Dec("SELECT COUNT(*) FROM bookings WHERE source='Walk-in'");
            var listed = bGrid.Rows.Cast<DataGridViewRow>().Any(r => ((Booking)r.Tag).CustomerName == "Rhea Santiago");
            return after == walkInsBefore + 1 && listed ? "listed" : $"FAIL count {walkInsBefore}->{after} listed {listed}";
        });

        SelectId(bGrid, idVoidTab, "void-from-tab booking");
        var voidTarget = (Booking)bGrid.SelectedItem;
        bot.Expect("void reason from Billing tab", Bot.Reason("Shoot was a free retake", f => H.Snap(f, "ui-void-reason")));
        H.Click(btnVoid);
        await WaitFor(() => bot.Pending == 0, 8000); await Wait(1200);
        H.Try("U09", "FS", "Void bill from the Billing tab voids it and removes it from the list", () =>
        {
            var st = H.Str("SELECT status FROM bookings WHERE id=@id", "@id", voidTarget.Id);
            var still = bGrid.Rows.Cast<DataGridViewRow>().Any(r => ((Booking)r.Tag).Id == voidTarget.Id);
            return st == "Voided" && !still ? voidTarget.BookingNo + " voided" : $"FAIL {st}, still listed {still}";
        });

        // Billing dialog: tax row + Void bill inside the bill
        SelectId(bGrid, idVoidDialog, "void-in-bill booking");
        var dlgTarget = (Booking)bGrid.SelectedItem;
        bot.Expect("billing dialog: check, then Void bill...", f =>
        {
            if (f.GetType().Name != "BillingDialog") return false;
            H.Snap(f, "ui-billing-dialog");
            var summary = H.Field<BillSummary>(f, "_summary");
            var totals = (BillTotals)H.Field(summary, "_totals");
            var v = H.Field<LsButton>(f, "_btnVoid");
            H.Check("U10", "FS", "bill shows tax at 6% and the total includes it", totals.TaxRate == 6m && totals.Total == totals.Subtotal + totals.TaxAmount,
                $"subtotal {totals.Subtotal} tax {totals.TaxAmount} total {totals.Total} balance {totals.BalanceDue}");
            H.Check("U11", "USA", "Void bill... is inside the bill (before payment)", v.Visible && v.Enabled, v.Text);
            H.ClickLater(v);
            return true;
        });
        bot.Expect("void reason inside bill", Bot.Reason("Duplicate booking"));
        H.Click(H.Field<LsButton>(billing, "_btnBill"));
        await WaitFor(() => bot.Pending == 0, 10000); await Wait(1500);
        H.Try("U12", "FS", "voiding inside the bill closes it and voids the booking (no receipt)", () =>
        {
            var st = H.Str("SELECT status FROM bookings WHERE id=@id", "@id", dlgTarget.Id);
            var tx = H.Dec("SELECT COUNT(*) FROM transactions WHERE booking_id=@id", "@id", dlgTarget.Id);
            var open = Application.OpenForms.Cast<Form>().Any(f => f.GetType().Name == "BillingDialog");
            return st == "Voided" && tx == 0 && !open ? "voided, 0 receipts" : $"FAIL {st} tx {tx} dialogOpen {open}";
        });

        // Bill + pay through the UI (receipt is compact)
        SelectId(bGrid, idPay, "pay booking");
        bot.Expect("billing dialog: pay cash", f =>
        {
            if (f.GetType().Name != "BillingDialog") return false;
            var totals = (BillTotals)H.Field(H.Field<BillSummary>(f, "_summary"), "_totals");
            H.Field<Control>(f, "_txtTendered").Text = totals.BalanceDue.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        bot.Expect("confirm payment", Bot.Message("Complete this payment?", true));
        bot.Expect("receipt dialog", f =>
        {
            if (f.GetType().Name != "ReceiptDialog") return false;
            H.Snap(f, "ui-receipt-dialog");
            var pageH = (float)H.Field(f, "_pageH");
            H.Check("U13", "FS", "receipt after payment is compact (page height < half letter)", pageH < 612f, pageH + "pt");
            H.ClickLater(H.Field<Control>(f, "SecondaryButton"));
            return true;
        });
        H.Click(H.Field<LsButton>(billing, "_btnBill"));
        await WaitFor(() => bot.Pending == 0, 12000); await Wait(1200);
        H.Try("U13b", "FS", "paying through the UI marks the booking Paid with a taxed receipt", () =>
        {
            var st = H.Str("SELECT status FROM bookings WHERE id=@id", "@id", idPay);
            var tax = H.Str("SELECT tax_amount FROM transactions WHERE booking_id=@id", "@id", idPay);
            return st == "Paid" && tax == "150.00" ? "Paid, tax 150.00" : $"FAIL status {st}, tax {tax}";
        });
        if (bot.Pending > 0) { H.Check("BOT", "-", "bot handlers left over after payment", false, bot.Pending.ToString()); bot.Clear(); }

        // ---- Sales (#4: no void)
        var sales = await OpenPage<SalesPage>(Permissions.AddService, 2);
        H.Try("U14", "FS", "Sales has no Void button (paid receipts are final)", () =>
        {
            H.Snap(main, "ui-sales");
            var texts = H.Tree(sales).OfType<LsButton>().Where(b => b.Visible).Select(b => b.Text).ToList();
            return !texts.Any(t => t.IndexOf("void", StringComparison.OrdinalIgnoreCase) >= 0) ? string.Join(", ", texts) : "FAIL " + string.Join(", ", texts);
        });

        // ---- Reports (#7, #9)
        var create = await OpenPage<CreateReportPage>(Permissions.Reports, 0);
        await WaitFor(() => H.Field(create, "_data") != null, 8000); await Wait(500);
        H.Try("U15", "USA", "Reports: filters in one row on top, preview below, Print underneath", () =>
        {
            H.Snap(main, "ui-reports-create");
            Control C(string n) => H.Field<Control>(create, n);
            var top = C("_type").Top;
            var oneRow = new[] { "_period", "_from", "_to" }.All(n => C(n).Top == top);
            var ordered = C("_type").Right < C("_period").Left && C("_period").Right < C("_from").Left && C("_from").Right < C("_to").Left;
            var inside = C("_to").Right <= create.ClientSize.Width;
            var preview = C("_preview");
            var below = preview.Top > C("_to").Bottom && C("_btnPrint").Top > preview.Bottom && C("_btnPrint").Bottom <= create.ClientSize.Height;
            var fullWidth = preview.Width >= create.ClientSize.Width - 2;
            var inHeader = H.Field<FlowLayoutPanel>(create, "Actions").Controls.Contains(C("_btnPrint"));
            return oneRow && ordered && inside && below && fullWidth && !inHeader ? $"row y={top}, preview {preview.Width}x{preview.Height}" :
                $"FAIL oneRow {oneRow} ordered {ordered} inside {inside} below {below} fullWidth {fullWidth} printInHeader {inHeader}";
        });
        H.Try("U16", "USA", "summary line has no verification code wording", () =>
        {
            var s = H.Field<Label>(create, "_summary").Text;
            return s.Length > 0 && s.IndexOf("code", StringComparison.OrdinalIgnoreCase) < 0 ? s.Replace("\n", " / ") : "FAIL '" + s + "'";
        });
        H.Try("U17", "USA", "Reports has only Create report and History tabs", () =>
        {
            var view = H.Field<Control>(main, "_current");
            var tabs = (System.Collections.IList)H.Field(H.Field<Control>(view, "_tabs"), "_items");
            var names = tabs.Cast<object>().Select(o => o.ToString()).ToList();
            return names.SequenceEqual(new[] { "Create report", "History" }) ? string.Join(", ", names) : "FAIL " + string.Join(", ", names);
        });
        // Print report opens the big preview window first (#16); closing it prints nothing.
        var reportsBefore = H.Dec("SELECT COUNT(*) FROM report_logs");
        bot.Expect("report preview window", f =>
        {
            if (f.GetType().Name != "ReportPreviewDialog") return false;
            H.Snap(f, "ui-report-preview");
            var label = H.Field<Label>(f, "_pageLabel").Text;
            var prev = H.Field<LsButton>(f, "_btnPrev");
            var primary = H.Field<LsButton>(f, "PrimaryButton").Text;
            H.Check("U17b", "USA", "Print report opens the preview window: Page 1 of N, Previous off, Print report / Close",
                label.StartsWith("Page 1 of") && !prev.Enabled && primary == "Print report" && f.Width >= 600,
                $"'{label}', prev {prev.Enabled}, '{primary}', {f.Width}x{f.Height}");
            H.ClickLater(H.Field<Control>(f, "SecondaryButton"));
            return true;
        });
        H.ClickLater(H.Field<LsButton>(create, "_btnPrint"));
        await WaitFor(() => bot.Pending == 0, 10000); await Wait(800);
        H.Check("U17c", "SEC", "closing the preview issues no report number", H.Dec("SELECT COUNT(*) FROM report_logs") == reportsBefore);
        var history = await OpenPage<HistoryPage>(Permissions.Reports, 1);
        H.Snap(main, "ui-reports-history");

        // ---- Settings: Studio tax field, Users deactivate (#5)
        var studio = await OpenPage<StudioPage>(Permissions.Settings, 3);
        H.Try("U18", "USA", "Settings > Studio shows the tax rate field (6) beside Contact number", () =>
        {
            H.Snap(main, "ui-settings-studio");
            var tax = H.Field<Control>(studio, "_txtTax"); var contact = H.Field<Control>(studio, "_txtContact");
            return tax.Text == "6" && tax.Top == contact.Top && tax.Left > contact.Right && tax.Bottom < studio.ClientSize.Height ? "ok" : $"FAIL text '{tax.Text}' tax {tax.Bounds} contact {contact.Bounds}";
        });
        H.Try("U25", "USA", "Settings has no Add-ons tab (Users, Roles & access, Packages, Studio, Email)", () =>
        {
            var view = H.Field<Control>(main, "_current");
            var tabs = (System.Collections.IList)H.Field(H.Field<Control>(view, "_tabs"), "_items");
            var names = tabs.Cast<object>().Select(o => o.ToString()).ToList();
            return names.SequenceEqual(new[] { "Users", "Roles & access", "Packages", "Studio", "Email" }) ? string.Join(", ", names) : "FAIL " + string.Join(", ", names);
        });
        // Keep before Discard (#19): the keep option is the primary, first and focused button; choosing it returns False.
        bot.Expect("keep/discard confirm", Bot.Message("Discard this bill?", false, f =>
        {
            H.Snap(f, "ui-confirm-discard");
            var keep = H.Field<LsButton>(f, "_no"); var discard = H.Field<LsButton>(f, "_yes");
            H.Check("U26", "USA", "ConfirmDiscard: 'Keep editing' is primary, left of Discard and focused",
                keep.Text == "Keep editing" && discard.Text == "Discard" && keep.Kind == ButtonVariant.Primary && keep.Left < discard.Left && keep.Focused,
                $"{keep.Text}({keep.Kind}) / {discard.Text}({discard.Kind}); focused {(keep.Focused ? "keep" : discard.Focused ? "discard" : "none")}");
        }));
        var discarded = LenSync.UI.Dialogs.LsDialog.ConfirmDiscard("Your changes to this bill will be lost.", "Discard this bill?");
        H.Check("U26b", "FS", "choosing Keep editing returns False (nothing discarded)", !discarded);

        var users = await OpenPage<UsersPage>(Permissions.Settings, 0);
        var ugrid = H.Field<LsGrid>(users, "_grid");
        // A user to deactivate: create a cashier for the cashier test later.
        var cashierRole = UserAdmin.ListRoles().First(r => r.Name == "Cashier");
        var created = UserAdmin.CreateUser("Test Cashier", "test.cashier", "cashier@example.com", cashierRole.Id);
        cashierTemp = (string)created.Value;
        await users.ReloadAsync();
        ugrid.SelectWhere(o => ((UserSummary)o).Username == "test.cashier");
        var cashierId = ((UserSummary)ugrid.SelectedItem).Id;
        bot.Expect("deactivate: answer No", Bot.Message("Deactivate this account?", false, f =>
        {
            H.Snap(f, "ui-deactivate-confirm");
            var yesBtn = H.Field<LsButton>(f, "_yes"); var noBtn = H.Field<LsButton>(f, "_no");
            var msg = (string)H.Field(f, "_message");
            // Keep before Discard: the safe "No, keep active" is the primary (dark) button, first (left) and focused.
            bool safeFirst = noBtn.Left < yesBtn.Left && noBtn.Kind == ButtonVariant.Primary && yesBtn.Kind == ButtonVariant.Secondary;
            H.Check("U19", "USA", "deactivate asks Yes/No ('No, keep active' is the primary, first, focused)",
                yesBtn.Text == "Yes, deactivate" && noBtn.Text == "No, keep active" && msg.StartsWith("Are you sure") && safeFirst && noBtn.Focused,
                $"{yesBtn.Text} / {noBtn.Text}; safe first+primary: {safeFirst}; focused: {(noBtn.Focused ? "No" : yesBtn.Focused ? "Yes" : "none")}");
        }));
        H.Click(H.Field<LsButton>(users, "_btnActive"));
        await WaitFor(() => bot.Pending == 0, 8000); await Wait(1000);
        var stillActive = H.Dec("SELECT is_active FROM users WHERE id=@id", "@id", cashierId) == 1m;
        H.Check("U20", "FS", "answering No keeps the account active", stillActive);
        ugrid.SelectWhere(o => ((UserSummary)o).Id == cashierId);
        bot.Expect("deactivate: answer Yes", Bot.Message("Deactivate this account?", true));
        H.Click(H.Field<LsButton>(users, "_btnActive"));
        await WaitFor(() => bot.Pending == 0, 8000); await Wait(1200);
        H.Check("U21", "FS", "answering Yes deactivates it", H.Dec("SELECT is_active FROM users WHERE id=@id", "@id", cashierId) == 0m);
        UserAdmin.SetActive(cashierId, true);

        // ---- #17 in the UI: New user with the Admin role -> approval card (password mode: no SMTP here) -> created
        bot.Expect("new admin: user dialog", f =>
        {
            if (f.GetType().Name != "UserDialog") return false;
            H.Field<Control>(f, "_txtName").Text = "Third Admin";
            H.Field<Control>(f, "_txtUser").Text = "admin.three";
            var roles = H.Field<List<Role>>(f, "_roles");
            H.Field<LsChoice>(f, "_role").SelectedIndex = roles.FindIndex(r => r.IsAdmin);
            H.Snap(f, "ui-user-dialog-admin");
            H.Check("U22", "USA", "choosing the Admin role shows the emailed-code hint", H.Field<Control>(f, "_adminHint").Visible);
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        bot.Expect("new admin: approval card", f =>
        {
            if (f.GetType().Name != "AdminCodeDialog") return false;
            // The code request runs when the card is shown: wait for it to switch to the password field.
            var poll = new System.Windows.Forms.Timer { Interval = 100 };
            int ticks = 0;
            poll.Tick += (s2, e2) =>
            {
                var pwd = H.Field<Control>(f, "_txtPassword");
                if (!pwd.Visible && ++ticks < 80) return;
                poll.Stop(); poll.Dispose();
                pwd.Text = "Admin@123";
                H.Snap(f, "ui-admin-code-dialog");
                H.Check("U23", "SEC", "no email possible: the approval card asks for the Admin's password", pwd.Visible,
                        H.Field<Control>(f, "_lblInfo").Text);
                H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            };
            poll.Start();
            return true;
        });
        bot.Expect("new admin: temporary password", f =>
        {
            if (f.GetType().Name != "TempPasswordDialog") return false;
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        H.ClickLater(H.Field<LsButton>(users, "_btnNew"));
        await WaitFor(() => bot.Pending == 0, 20000); await Wait(1500);
        bot.Clear();
        H.Check("U24", "FS", "the new Admin is saved after the password approval",
                H.Dec("SELECT COUNT(*) FROM users u JOIN roles r ON r.id = u.role_id WHERE u.username='admin.three' AND r.name='Admin'") == 1m);
        var thirdId = (int)H.Dec("SELECT id FROM users WHERE username='admin.three'");
        UserAdmin.SetActive(thirdId, false);

        // ---- reactivating that Admin from the Users page asks for the approval too
        users = await OpenPage<UsersPage>(Permissions.Settings, 0);
        await users.ReloadAsync(); await Wait(500);
        ugrid.SelectWhere(o => ((UserSummary)o).Id == thirdId);
        var waited = 0;
        bot.Expect("reactivate admin: approval card", f =>
        {
            if (f.GetType().Name != "AdminCodeDialog") return false;
            var pwd = H.Field<Control>(f, "_txtPassword");
            if (!pwd.Visible && ++waited < 60) return false;
            pwd.Text = "Admin@123";
            H.Snap(f, "ui-admin-reactivate-dialog");
            H.ClickLater(H.Field<Control>(f, "PrimaryButton"));
            return true;
        });
        H.ClickLater(H.Field<LsButton>(users, "_btnActive"));
        await WaitFor(() => bot.Pending == 0, 15000); await Wait(1200);
        H.Check("U27", "SEC", "Users: reactivating an Admin asks for the code or password first", bot.Pending == 0 && H.Dec("SELECT is_active FROM users WHERE id=@id", "@id", thirdId) == 1m,
                "active " + H.Dec("SELECT is_active FROM users WHERE id=@id", "@id", thirdId));
        bot.Clear();
        UserAdmin.SetActive(thirdId, false);

        // ---- the Downpayments report in Create report, at the smallest window
        var dpPage = await OpenPage<LenSync.Modules.Reports.CreateReportPage>(Permissions.Reports, 0);
        H.Field<LsSelect>(dpPage, "_type").SelectedIndex = Array.IndexOf(ReportTypes.All, ReportType.Downpayments);
        await WaitFor(() => (H.Field(dpPage, "_data") as ReportData)?.Type == ReportType.Downpayments, 8000); await Wait(500);
        H.Snap(main, "ui-report-downpayments");
        var typeProblems = LayoutProblems(dpPage);
        H.Check("U28", "USA", "Create report lists Downpayments; nothing overlaps", (H.Field(dpPage, "_data") as ReportData)?.Type == ReportType.Downpayments &&
                H.Field<Control>(dpPage, "_summary").Text.StartsWith("Received ₱") && typeProblems.Count == 0,
                H.Field<Control>(dpPage, "_summary").Text.Replace("\r", "").Replace("\n", " / ") + " " + string.Join("; ", typeProblems));

        // ---- layout sweep: every page at the minimum window and at a common laptop size
        bot.Clear();
        await LayoutSweep("1032x640");
        main.Size = new Size(1366, 768);
        await Wait(800);
        await LayoutSweep("1366x768");

        bot.Expect("exit question", Bot.Message("Exit LENSYNC", true));   // Close asks "Are you sure you want to exit?"
        main.Close(); main.Dispose(); main = null;
        Auth.SignOut("harness");
    }

    static string cashierTemp;

    // =============================================================================================== UI (cashier)
    static async Task CashierUi()
    {
        var r = Auth.SignIn("test.cashier", cashierTemp);
        if (!H.Check("C00", "SEC", "cashier signs in", r.Status == SignInStatus.Success, r.Status.ToString())) return;
        H.Try("C01", "SEC", "cashier can't void (server check)", () =>
        {
            var b = BookingAdmin.List(BookingFilter.All).First(x => x.BookingNo.EndsWith("0002"));
            try { Billing.VoidBill(b.Id, "trying to void"); return "FAIL allowed"; }
            catch (UnauthorizedAccessException) { return "UnauthorizedAccessException"; }
        });
        main = new MainForm { WindowState = FormWindowState.Normal, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, 40), Size = new Size(1032, 594) };
        main.Show(); main.Size = new Size(1032, 594);
        await Wait(1500);
        var billing = await OpenPage<BillingPage>(Permissions.AddService, 1);
        H.Try("C02", "SEC", "cashier's Billing tab hides Void bill", () =>
        {
            H.Snap(main, "ui-cashier-billing");
            return !H.Field<LsButton>(billing, "_btnVoid").Visible ? "hidden" : "FAIL visible";
        });
        // ---- an Admin changes this role while the cashier is working
        var roleId = Session.CurrentUser.RoleId;
        string Nav() => string.Join(",", ((System.Collections.IEnumerable)H.Field(main, "_nav")).Cast<Control>().Select(c => c.Text));
        Task Poll() => (Task)main.GetType().GetMethod("CheckAccessAsync", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(main, null);
        void Grant(string key) => Db.Execute("INSERT INTO role_permissions (role_id, permission_id) SELECT @r, id FROM permissions WHERE perm_key=@k", Db.P("@r", roleId), Db.P("@k", key));
        void Revoke(string key) => Db.Execute("DELETE rp FROM role_permissions rp JOIN permissions p ON p.id = rp.permission_id WHERE rp.role_id=@r AND p.perm_key=@k", Db.P("@r", roleId), Db.P("@k", key));
        var navBefore = Nav();
        Grant(Permissions.VoidSale); Grant(Permissions.Reports);
        // It arrives while a dialog is open: the session follows at once, the screen waits for the dialog.
        string navDuring = null; Task polled = null; var allowedDuring = false;
        bot.Expect("dialog open during the change", f =>
        {
            if (f.GetType().Name != "LsDialogWindow") return false;
            if (polled == null) { polled = Poll(); return false; }
            if (!polled.IsCompleted || !Session.HasPermission(Permissions.Reports)) return false;
            navDuring = Nav(); allowedDuring = Session.HasPermission(Permissions.VoidSale);
            H.ClickLater(H.Field<Control>(f, "_no"));
            return true;
        });
        H.ClickLater(H.Field<Control>(main, "_btnSignOut"));
        await WaitFor(() => bot.Pending == 0, 8000);
        await WaitFor(() => Nav() != navBefore, 8000); await Wait(1500);
        var billingNow = H.Tree(main).OfType<BillingPage>().FirstOrDefault(c => c.Visible);
        H.Snap(main, "ui-access-granted");
        H.Check("C03", "SEC", "new permissions reach a logged-in cashier: Reports and Void bill appear, after the open dialog closes",
                navDuring == navBefore && allowedDuring && Nav() == navBefore.Replace("Add Service", "Add Service,Reports") && billingNow != null && H.Field<LsButton>(billingNow, "_btnVoid").Visible,
                $"before {navBefore}; during {navDuring}; after {Nav()}; Billing tab kept {billingNow != null}");
        Revoke(Permissions.VoidSale); Revoke(Permissions.Reports); Revoke(Permissions.AddService);
        await Poll(); await WaitFor(() => Nav() == "Dashboard", 8000); await Wait(900);
        H.Check("C04", "SEC", "a removed module closes at once and Dashboard opens", Nav() == "Dashboard" && H.Field(main, "_current") is DashboardView, Nav() + " / " + H.Field(main, "_current").GetType().Name);
        Grant(Permissions.AddService);
        Db.Execute("UPDATE users SET is_active=0 WHERE id=@id", Db.P("@id", Session.CurrentUserId));
        bot.Expect("deactivated message", Bot.Message("Account deactivated", true));
        var form = (MainForm)main;
        await Poll(); await WaitFor(() => form.SignedOut && !form.Visible, 8000);
        H.Check("C05", "SEC", "deactivating a logged-in account logs it out (message, no exit question)", form.SignedOut && !form.Visible && bot.Pending == 0, $"signed out {form.SignedOut}, window open {form.Visible}");
        bot.Clear();
        if (form.Visible) { bot.Expect("exit question", Bot.Message("Exit LENSYNC", true)); main.Close(); }
        main.Dispose();
        Auth.SignOut("harness");
    }
}
