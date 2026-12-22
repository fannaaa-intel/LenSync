Option Strict On
Option Explicit On
Option Infer On

Imports System.Data
Imports System.Globalization
Imports System.Security.Cryptography
Imports System.Text
Imports LenSync.Data
Imports LenSync.Models

Namespace Core

    ''' <summary>
    ''' Reports: build the report types and issue a printed report (number + record in one DB transaction).
    ''' The Verify feature was removed (panel revision 2026-11-24): nothing is shown to users, but report_logs still
    ''' records content_hash = SHA-256 of the report's data (canonical text) and verification_code = first 10 Base32
    ''' characters of HMAC-SHA256(content_hash + report_no) keyed with settings.report_secret, as an internal record.
    ''' </summary>
    Public NotInheritable Class ReportService

        Private Sub New()
        End Sub

        Public Const MaxDays As Integer = 366
        Private Shared ReadOnly PH As CultureInfo = CultureInfo.GetCultureInfo("en-PH")

        ' ================================================================ validation
        Public Shared Function RangeProblem(fromDay As Date, toDay As Date) As String
            If toDay.Date < fromDay.Date Then Return "The end date is before the start date."
            If (toDay.Date - fromDay.Date).TotalDays >= MaxDays Then Return "Choose a period of at most one year."
            Return Nothing
        End Function

        Public Shared Function PeriodText(fromDay As Date, toDay As Date) As String
            If fromDay.Date = toDay.Date Then Return fromDay.ToString("dddd, MMMM d, yyyy", PH)
            If fromDay.Year = toDay.Year Then Return $"{fromDay.ToString("MMM d", PH)} – {toDay.ToString("MMM d, yyyy", PH)}"
            Return $"{fromDay.ToString("MMM d, yyyy", PH)} – {toDay.ToString("MMM d, yyyy", PH)}"
        End Function

        ' ================================================================ build
        Public Shared Function Build(type As ReportType, fromDay As Date, toDay As Date) As ReportData
            Session.Demand(Permissions.Reports)
            Dim p = RangeProblem(fromDay, toDay)
            If p IsNot Nothing Then Throw New ArgumentException(p)
            Dim d = BuildCore(type, fromDay.Date, toDay.Date)
            d.BusinessName = AppSettings.GetValue(AppSettings.BusinessName, "LENSYNC Photo Studio")
            d.Address = AppSettings.GetValue(AppSettings.Address)
            d.Contact = AppSettings.GetValue(AppSettings.Contact)
            d.LogoPath = AppSettings.GetValue(AppSettings.LogoPath)
            d.SignaturePath = AppSettings.GetValue(AppSettings.SignaturePath)
            Return d
        End Function

        ''' <summary>The report's data only (no studio details, no proof): exactly what the fingerprint covers.</summary>
        Private Shared Function BuildCore(type As ReportType, fromDay As Date, toDay As Date) As ReportData
            Dim d As New ReportData With {.Type = type, .DateFrom = fromDay, .DateTo = toDay}
            If type = ReportType.Downpayments Then
                BuildDownpayments(d)   ' money received, not sales: it has its own summary
                Return d
            End If
            Dim tot = ReportRepository.Totals(fromDay, toDay)
            Dim receipts = Db.Int(tot, "receipts")
            Dim discounts = Convert.ToDecimal(tot("discounts"))
            Dim tax = Convert.ToDecimal(tot("tax"))
            d.NetSales = Convert.ToDecimal(tot("net"))
            d.Summary.Add(Pair("Net sales", Money.Format(d.NetSales)))
            d.Summary.Add(Pair("Receipts", receipts.ToString("#,##0", CultureInfo.InvariantCulture)))
            d.Summary.Add(Pair("Discounts given", Money.Format(discounts)))
            d.Summary.Add(Pair("Tax collected", Money.Format(tax)))
            d.Summary.Add(Pair("Voided bills", ReportRepository.VoidedBills(fromDay, toDay).ToString("#,##0", CultureInfo.InvariantCulture)))
            Select Case type
                Case ReportType.DailySales : d.Tables.Add(DailyTable(fromDay, toDay))
                Case ReportType.Transactions : d.Tables.Add(TransactionsTable(fromDay, toDay))
                Case ReportType.PaymentMethods : d.Tables.Add(MethodsTable(fromDay, toDay))
                Case ReportType.Staff : d.Tables.Add(StaffTable(fromDay, toDay))
                Case Else : d.Tables.AddRange(PackageTables(fromDay, toDay))
            End Select
            Return d
        End Function

        Private Shared Function Pair(k As String, v As String) As KeyValuePair(Of String, String)
            Return New KeyValuePair(Of String, String)(k, v)
        End Function

        Private Shared Function M(value As Decimal) As String
            Return Money.FormatPlain(value)
        End Function

        Private Shared Function N(value As Integer) As String
            Return value.ToString("#,##0", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function Dec(r As DataRow, column As String) As Decimal
            Dim v = r(column)
            Return If(TypeOf v Is DBNull, 0D, Convert.ToDecimal(v, CultureInfo.InvariantCulture))
        End Function

        Private Shared Function DailyTable(fromDay As Date, toDay As Date) As ReportTable
            Dim t As New ReportTable()
            ' Weights fit "Mon, Nov 24, 2026" and "1,234,567.00" on letter paper at the print body size.
            t.AddColumn("Date", 17)
            t.AddColumn("Receipts", 9, True)
            t.AddColumn("Gross (₱)", 14, True)
            t.AddColumn("Discounts (₱)", 13, True)
            t.AddColumn("Tax (₱)", 11, True)
            t.AddColumn("Net sales (₱)", 14, True)
            t.AddColumn("Downpayments (₱)", 18, True)
            t.AddColumn("Balances paid (₱)", 15, True)
            Dim byDay = ReportRepository.DailySales(fromDay, toDay).Rows.Cast(Of DataRow)().ToDictionary(Function(r) Convert.ToDateTime(r("d")).Date)
            Dim sums(6) As Decimal
            Dim day = fromDay
            While day <= toDay
                Dim r As DataRow = Nothing
                Dim values = {0D, 0D, 0D, 0D, 0D, 0D, 0D}
                If byDay.TryGetValue(day, r) Then
                    values = {Dec(r, "receipts"), Dec(r, "gross"), Dec(r, "discounts"), Dec(r, "tax"), Dec(r, "net"), Dec(r, "downpayments"), Dec(r, "balances")}
                End If
                For i = 0 To 6
                    sums(i) += values(i)
                Next
                t.AddRow(False, day.ToString("ddd, MMM d, yyyy", PH), N(CInt(values(0))), M(values(1)), M(values(2)), M(values(3)), M(values(4)), M(values(5)), M(values(6)))
                day = day.AddDays(1)
            End While
            t.Totals = {"Total", N(CInt(sums(0))), M(sums(1)), M(sums(2)), M(sums(3)), M(sums(4)), M(sums(5)), M(sums(6))}
            t.Note = "Net sales = gross − discounts + tax. Downpayments are counted on the day of the receipt they were applied to."
            Return t
        End Function

        Private Shared Function TransactionsTable(fromDay As Date, toDay As Date) As ReportTable
            Dim t As New ReportTable()
            ' Widths fit "Nov 10, 2026 12:24 PM" and a full-name cashier on letter paper at the print body size.
            t.AddColumn("Receipt no.", 14)
            t.AddColumn("Date & time", 20)
            t.AddColumn("Customer", 17)
            t.AddColumn("Cashier", 19)
            t.AddColumn("Paid via", 9)
            t.AddColumn("Total (₱)", 11, True)
            t.AddColumn("Status", 10)
            Dim net = 0D
            For Each r As DataRow In ReportRepository.Transactions(fromDay, toDay).Rows
                Dim voided = Db.Str(r, "status") = "Voided"
                Dim total = Dec(r, "total")
                If Not voided Then net += total
                t.AddRow(voided, Db.Str(r, "receipt_no"), Convert.ToDateTime(r("created_at")).ToString("MMM d, yyyy h:mm tt", PH),
                         Db.Str(r, "customer_name"), Db.Str(r, "cashier"), Db.Str(r, "payment_method"), M(total), Db.Str(r, "status"))
            Next
            t.Totals = {"Total", "", "", "", "", M(net), ""}
            t.Note = "Totals include tax. Receipts voided before voiding moved to Billing are listed lighter and not added to the total."
            Return t
        End Function

        Private Shared Function MethodsTable(fromDay As Date, toDay As Date) As ReportTable
            Dim t As New ReportTable()
            t.AddColumn("Payment method", 28)
            t.AddColumn("Downpayments (₱)", 24, True)
            t.AddColumn("Balance payments (₱)", 24, True)
            t.AddColumn("Total received (₱)", 24, True)
            Dim dps = ReportRepository.DownpaymentsByMethod(fromDay, toDay).Rows.Cast(Of DataRow)().ToDictionary(Function(r) Db.Str(r, "method"), Function(r) Dec(r, "amount"))
            Dim bals = ReportRepository.BalancesByMethod(fromDay, toDay).Rows.Cast(Of DataRow)().ToDictionary(Function(r) Db.Str(r, "method"), Function(r) Dec(r, "amount"))
            Dim sumDp = 0D, sumBal = 0D
            For Each method In PaymentMethods.All
                Dim dp = 0D, bal = 0D
                dps.TryGetValue(method, dp)
                bals.TryGetValue(method, bal)
                sumDp += dp
                sumBal += bal
                t.AddRow(False, PaymentMethods.Label(method), M(dp), M(bal), M(dp + bal))
            Next
            t.Totals = {"Total", M(sumDp), M(sumBal), M(sumDp + sumBal)}
            t.Note = "Total received equals net sales: each receipt's downpayment plus the balance paid when it was billed."
            Return t
        End Function

        Private Shared Function StaffTable(fromDay As Date, toDay As Date) As ReportTable
            Dim t As New ReportTable()
            t.AddColumn("Cashier", 34)
            t.AddColumn("Receipts", 13, True)
            t.AddColumn("Net sales (₱)", 19, True)
            t.AddColumn("Discounts (₱)", 17, True)
            t.AddColumn("Tax (₱)", 17, True)
            Dim receipts = 0
            Dim net = 0D, disc = 0D, tax = 0D
            For Each r As DataRow In ReportRepository.ByStaff(fromDay, toDay).Rows
                Dim rc = CInt(Dec(r, "receipts"))
                Dim nv = Dec(r, "net"), dv = Dec(r, "discounts"), tv = Dec(r, "tax")
                receipts += rc : net += nv : disc += dv : tax += tv
                t.AddRow(False, $"{Db.Str(r, "cashier")} ({Db.Str(r, "username")})", N(rc), M(nv), M(dv), M(tv))
            Next
            t.Totals = {"Total", N(receipts), M(net), M(disc), M(tax)}
            Return t
        End Function

        ''' <summary>
        ''' Downpayments by the day received. The sales reports count one only when its bill is paid, so this is where the
        ''' money of open, voided and cancelled bookings shows.
        ''' </summary>
        Private Shared Sub BuildDownpayments(d As ReportData)
            Const none As String = "No downpayments in this period."
            Dim t As New ReportTable With {.EmptyText = none}
            t.AddColumn("Booking no.", 14)
            t.AddColumn("Received", 20)
            t.AddColumn("Customer", 18)
            t.AddColumn("Paid via", 9)
            t.AddColumn("Reference no.", 15)
            t.AddColumn("Amount (₱)", 11, True)
            t.AddColumn("Booking now", 15)
            Dim groups = {"On a receipt", "Not billed yet", "Voided", "Cancelled"}
            Dim counts(3) As Integer
            Dim sums(3) As Decimal
            For Each r As DataRow In ReportRepository.DownpaymentsReceived(d.DateFrom, d.DateTo).Rows
                Dim amount = Dec(r, "amount")
                Dim receipt = Db.Str(r, "receipt_no")
                Dim g = 1
                Select Case Db.Str(r, "status")
                    Case BookingStatus.Paid : g = 0
                    Case BookingStatus.Voided : g = 2
                    Case BookingStatus.Cancelled : g = 3
                End Select
                counts(g) += 1
                sums(g) += amount
                t.AddRow(False, Db.Str(r, "booking_no"), Convert.ToDateTime(r("received_at")).ToString("MMM d, yyyy h:mm tt", PH),
                         Db.Str(r, "customer_name"), Db.Str(r, "method"), Db.Str(r, "ref_no"), M(amount),
                         If(g = 0 AndAlso Not String.IsNullOrEmpty(receipt), receipt, groups(g)))
            Next
            d.NetSales = sums.Sum()
            t.Totals = {"Total", "", "", "", "", M(d.NetSales), ""}
            t.Note = "Counted on the day the downpayment was received. The sales reports count it on the day of its receipt instead."
            d.Tables.Add(t)

            Dim s As New ReportTable With {.Title = "Where these downpayments are now", .EmptyText = none}
            s.AddColumn("Booking now", 50)
            s.AddColumn("Bookings", 20, True)
            s.AddColumn("Amount (₱)", 30, True)
            For i = 0 To groups.Length - 1
                s.AddRow(False, groups(i), N(counts(i)), M(sums(i)))
            Next
            s.Totals = {"Total", N(counts.Sum()), M(d.NetSales)}
            s.Note = "LENSYNC doesn't record refunds: check voided and cancelled bookings against the studio's own refund records."
            d.Tables.Add(s)

            d.Summary.Add(Pair("Received", Money.Format(d.NetSales)))
            d.Summary.Add(Pair("On receipts", Money.Format(sums(0))))
            d.Summary.Add(Pair("Not billed yet", Money.Format(sums(1))))
            d.Summary.Add(Pair("Voided, cancelled", Money.Format(sums(2) + sums(3))))
        End Sub

        Private Shared Function PackageTables(fromDay As Date, toDay As Date) As List(Of ReportTable)
            Dim result As New List(Of ReportTable)
            ' Extras (and old add-on lines) all show under "Other items"; the table is left out when there are none.
            For Each spec In {Tuple.Create(True, "Packages", "Package", "Times billed"),
                              Tuple.Create(False, "Other items", "Item", "Quantity")}
                Dim rows = ReportRepository.ItemsByName(fromDay, toDay, spec.Item1)
                If Not spec.Item1 AndAlso rows.Rows.Count = 0 Then Continue For
                Dim t As New ReportTable With {.Title = spec.Item2}
                t.AddColumn(spec.Item3, 50)
                t.AddColumn(spec.Item4, 16, True)
                t.AddColumn("Receipts", 14, True)
                t.AddColumn("Amount (₱)", 20, True)
                Dim qty = 0, rc = 0
                Dim amount = 0D
                For Each r As DataRow In rows.Rows
                    Dim q = CInt(Dec(r, "qty")), c = CInt(Dec(r, "receipts"))
                    Dim a = Dec(r, "amount")
                    qty += q : rc += c : amount += a
                    t.AddRow(False, Db.Str(r, "name"), N(q), N(c), M(a))
                Next
                t.Totals = {"Total", N(qty), "", M(amount)}
                result.Add(t)
            Next
            result(result.Count - 1).Note = "Amounts are before discounts and tax (see Discounts given and Tax collected in the summary)."
            Return result
        End Function

        ' ================================================================ proof
        ''' <summary>SHA-256 (lowercase hex) of the report's data in a fixed text form.</summary>
        Public Shared Function ComputeHash(d As ReportData) As String
            Dim sb As New StringBuilder()
            sb.Append("LENSYNC-REPORT/1").Append(vbLf)
            sb.Append(ReportTypes.Key(d.Type)).Append(vbLf)
            sb.Append(d.DateFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(vbLf)
            sb.Append(d.DateTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(vbLf)
            For Each kv In d.Summary
                sb.Append(kv.Key).Append("=").Append(kv.Value).Append(vbLf)
            Next
            For Each t In d.Tables
                sb.Append("#").Append(t.Title).Append(vbLf)
                sb.Append(String.Join("|", t.Columns.Select(Function(c) c.Header))).Append(vbLf)
                For i = 0 To t.Rows.Count - 1
                    sb.Append(String.Join("|", t.Rows(i))).Append(If(t.Muted(i), "|~", "")).Append(vbLf)
                Next
                If t.Totals IsNot Nothing Then sb.Append("T|").Append(String.Join("|", t.Totals)).Append(vbLf)
            Next
            Using sha = SHA256.Create()
                Dim bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))
                Return String.Concat(bytes.Select(Function(b) b.ToString("x2", CultureInfo.InvariantCulture)))
            End Using
        End Function

        ''' <summary>First 10 Base32 characters of HMAC-SHA256(contentHash + reportNo) with the studio's report secret.</summary>
        Public Shared Function ComputeCode(contentHash As String, reportNo As String) As String
            Dim secret = AppSettings.GetValue(AppSettings.ReportSecret)
            If String.IsNullOrEmpty(secret) Then
                AppSettings.EnsureReportSecret()
                secret = AppSettings.GetValue(AppSettings.ReportSecret)
            End If
            Using h As New HMACSHA256(Encoding.UTF8.GetBytes(secret))
                Return Base32(h.ComputeHash(Encoding.UTF8.GetBytes(contentHash & reportNo))).Substring(0, 10)
            End Using
        End Function

        Private Shared Function Base32(data As Byte()) As String
            Const alphabet As String = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"
            Dim sb As New StringBuilder()
            Dim buffer = 0, bits = 0
            For Each b In data
                buffer = (buffer << 8) Or b
                bits += 8
                While bits >= 5
                    sb.Append(alphabet((buffer >> (bits - 5)) And 31))
                    bits -= 5
                End While
                buffer = buffer And ((1 << bits) - 1)
            Next
            If bits > 0 Then sb.Append(alphabet((buffer << (5 - bits)) And 31))
            Return sb.ToString()
        End Function

        ' ================================================================ issue / history
        ''' <summary>
        ''' Gives the report its number (and the internal hash/code record), records it in report_logs with the printer,
        ''' and audits it, all in one DB transaction. Call right before printing; on failure the report stays unissued.
        ''' </summary>
        Public Shared Sub Issue(d As ReportData, printerName As String)
            Session.Demand(Permissions.Reports)
            Dim at = DateTime.Now
            at = New DateTime(at.Year, at.Month, at.Day, at.Hour, at.Minute, at.Second)
            Dim hash = ComputeHash(d)
            Try
                Db.InTransaction(
                    Sub(conn, tx)
                        d.ReportNo = Db.NextDocumentNo(conn, tx, "RPT", 4)
                        d.ContentHash = hash
                        d.VerificationCode = ComputeCode(hash, d.ReportNo)
                        d.GeneratedBy = Session.CurrentUser.FullName
                        d.GeneratedAt = at
                        d.PrinterName = If(printerName, "")
                        Dim logId = ReportRepository.InsertLog(conn, tx, d, $"{{""type"":""{ReportTypes.Key(d.Type)}""}}", Session.CurrentUserId)
                        AuditLog.Write(conn, tx, AuditActions.ReportPrint, "report_logs", logId,
                                       $"{d.ReportNo}: {d.Title}, {PeriodText(d.DateFrom, d.DateTo)}, {d.MainFigureLabel.ToLowerInvariant()} {Money.Format(d.NetSales)}, printed on '{d.PrinterName}'")
                    End Sub)
            Catch
                d.ReportNo = ""
                d.ContentHash = ""
                d.VerificationCode = ""
                d.GeneratedAt = Nothing
                Throw
            End Try
        End Sub

        Public Shared Function History() As List(Of ReportLog)
            Session.Demand(Permissions.Reports)
            Return ReportRepository.ListLogs()
        End Function

    End Class

End Namespace
