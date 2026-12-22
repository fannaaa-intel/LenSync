Option Strict On
Option Explicit On
Option Infer On

Imports System.Data
Imports MySql.Data.MySqlClient
Imports LenSync.Core
Imports LenSync.Models

Namespace Data

    ''' <summary>
    ''' SQL for sales (transactions + transaction_items). Completed receipts are final and never deleted; status
    ''' 'Voided' only exists on receipts voided before voiding moved to Billing (2026-11-24).
    ''' </summary>
    Public NotInheritable Class TransactionRepository

        Private Sub New()
        End Sub

        Public Shared Function Insert(conn As MySqlConnection, tx As MySqlTransaction, receiptNo As String, bookingId As Integer,
                                      totals As BillTotals, discount As Discount, method As String, referenceNo As String,
                                      tendered As Decimal, change As Decimal, cashierId As Integer) As Integer
            Const sql As String =
                "INSERT INTO transactions (receipt_no, booking_id, subtotal, discount_type, discount_value, discount_amount, discount_reason, " &
                "tax_rate, tax_amount, total, downpayment, balance_due, payment_method, reference_no, amount_tendered, change_amount, status, cashier_id) " &
                "VALUES (@no, @booking, @sub, @dtype, @dvalue, @damount, @dreason, @taxrate, @tax, @total, @dp, @balance, @method, @ref, @tendered, " &
                "@change, 'Completed', @cashier); SELECT LAST_INSERT_ID();"
            Dim hasDiscount = discount IsNot Nothing AndAlso totals.DiscountAmount > 0D
            Using cmd = Db.Command(conn, sql, tx,
                    Db.P("@no", receiptNo), Db.P("@booking", bookingId), Db.P("@sub", totals.Subtotal),
                    Db.P("@dtype", If(hasDiscount, discount.Kind, Nothing)), Db.P("@dvalue", If(hasDiscount, discount.Value, 0D)),
                    Db.P("@damount", totals.DiscountAmount), Db.P("@dreason", If(hasDiscount, discount.Reason, Nothing)),
                    Db.P("@taxrate", totals.TaxRate), Db.P("@tax", totals.TaxAmount),
                    Db.P("@total", totals.Total), Db.P("@dp", totals.Downpayment), Db.P("@balance", totals.BalanceDue),
                    Db.P("@method", method), Db.P("@ref", If(String.IsNullOrEmpty(referenceNo), Nothing, referenceNo)),
                    Db.P("@tendered", tendered), Db.P("@change", change), Db.P("@cashier", cashierId))
                Return Db.ConvertValue(Of Integer)(cmd.ExecuteScalar())
            End Using
        End Function

        Public Shared Sub InsertItem(conn As MySqlConnection, tx As MySqlTransaction, transactionId As Integer, line As BillLine)
            Const sql As String =
                "INSERT INTO transaction_items (transaction_id, item_type, ref_id, description, qty, unit_price, line_total) " &
                "VALUES (@tx, @type, @ref, @desc, @qty, @price, @total)"
            Using cmd = Db.Command(conn, sql, tx,
                    Db.P("@tx", transactionId), Db.P("@type", line.ItemType),
                    Db.P("@ref", If(line.RefId.HasValue, CObj(line.RefId.Value), Nothing)), Db.P("@desc", line.Description),
                    Db.P("@qty", line.Qty), Db.P("@price", line.UnitPrice), Db.P("@total", line.LineTotal))
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>
        ''' Where a GCash/Maya reference number is already recorded ("receipt AR-2026-000012 (Ana Cruz)" or "the downpayment
        ''' of BK-2026-0004 (Ana Cruz)"), or "" if it's new. Voided receipts don't count.
        ''' </summary>
        Public Shared Function ReferenceUsedOn(conn As MySqlConnection, tx As MySqlTransaction, method As String, reference As String) As String
            If String.IsNullOrEmpty(reference) Then Return ""
            Const sql As String =
                "SELECT CONCAT('receipt ', t.receipt_no, ' (', b.customer_name, ')') FROM transactions t JOIN bookings b ON b.id = t.booking_id " &
                "WHERE t.payment_method = @m AND t.reference_no = @r AND t.status = 'Completed' " &
                "UNION ALL SELECT CONCAT('the downpayment of ', booking_no, ' (', customer_name, ')') FROM bookings " &
                "WHERE downpayment_method = @m AND downpayment_ref = @r AND downpayment > 0 LIMIT 1"
            Using cmd = Db.Command(conn, sql, tx, Db.P("@m", method), Db.P("@r", reference))
                Return If(Db.ConvertValue(Of String)(cmd.ExecuteScalar()), "")
            End Using
        End Function

        ''' <summary>
        ''' Sales newest first. <paramref name="fromDate"/> Nothing = all dates. <paramref name="search"/> (optional) matches the
        ''' receipt no., customer, booking no. or payment reference.
        ''' </summary>
        Public Shared Function List(fromDate As DateTime?, Optional limit As Integer = BookingRepository.ListLimit,
                                    Optional search As String = "") As List(Of SaleSummary)
            Dim sql =
                "SELECT t.id, t.receipt_no, t.created_at, b.customer_name, b.booking_no, t.payment_method, IFNULL(t.reference_no, '') AS reference_no, " &
                "t.total, t.balance_due, u.full_name AS cashier, t.status FROM transactions t " &
                "JOIN bookings b ON b.id = t.booking_id JOIN users u ON u.id = t.cashier_id WHERE 1 = 1" &
                If(fromDate.HasValue, " AND t.created_at >= @from", "") &
                If(String.IsNullOrWhiteSpace(search), "",
                   " AND (t.receipt_no LIKE @q OR b.customer_name LIKE @q OR b.booking_no LIKE @q OR t.reference_no LIKE @q)") &
                " ORDER BY t.created_at DESC, t.id DESC LIMIT @limit"
            Dim params As New List(Of MySqlParameter) From {Db.P("@limit", Math.Max(1, Math.Min(BookingRepository.ListLimit, limit)))}
            If fromDate.HasValue Then params.Add(Db.P("@from", fromDate.Value))
            If Not String.IsNullOrWhiteSpace(search) Then params.Add(Db.P("@q", Db.LikeText(search)))
            Return Db.Query(sql, params.ToArray()).Rows.Cast(Of DataRow)().Select(
                Function(r) New SaleSummary With {
                    .Id = Db.Int(r, "id"), .ReceiptNo = Db.Str(r, "receipt_no"), .CreatedAt = Convert.ToDateTime(r("created_at")),
                    .CustomerName = Db.Str(r, "customer_name"), .BookingNo = Db.Str(r, "booking_no"),
                    .PaymentMethod = Db.Str(r, "payment_method"), .ReferenceNo = Db.Str(r, "reference_no"), .Total = Convert.ToDecimal(r("total")),
                    .BalanceDue = Convert.ToDecimal(r("balance_due")), .CashierName = Db.Str(r, "cashier"), .Status = Db.Str(r, "status")}).ToList()
        End Function

        ''' <summary>The receipt's sale data (studio details are added by the caller). Nothing if it doesn't exist.</summary>
        Public Shared Function GetReceipt(id As Integer) As Receipt
            Const sql As String =
                "SELECT t.*, b.booking_no, b.customer_name, IFNULL(b.contact_no, '') AS contact_no, b.schedule_at, " &
                "IFNULL(b.downpayment_method, '') AS dp_method, IFNULL(b.downpayment_ref, '') AS dp_ref, " &
                "IF(t.downpayment > 0, IFNULL(b.downpayment_at, b.created_at), NULL) AS dp_at, u.full_name AS cashier " &
                "FROM transactions t JOIN bookings b ON b.id = t.booking_id JOIN users u ON u.id = t.cashier_id WHERE t.id = @id"
            Using conn = Db.Open()
                Dim head As DataRow
                Using cmd = Db.Command(conn, sql, Nothing, Db.P("@id", id))
                    Using reader = cmd.ExecuteReader()
                        Dim t As New DataTable()
                        t.Load(reader)
                        If t.Rows.Count = 0 Then Return Nothing
                        head = t.Rows(0)
                    End Using
                End Using
                Dim r As New Receipt With {
                    .TransactionId = id, .ReceiptNo = Db.Str(head, "receipt_no"), .CreatedAt = Convert.ToDateTime(head("created_at")),
                    .BookingNo = Db.Str(head, "booking_no"), .CustomerName = Db.Str(head, "customer_name"), .ContactNo = Db.Str(head, "contact_no"),
                    .ScheduleAt = Convert.ToDateTime(head("schedule_at")),
                    .Subtotal = Convert.ToDecimal(head("subtotal")), .DiscountType = If(Db.Str(head, "discount_type"), ""),
                    .DiscountValue = Convert.ToDecimal(head("discount_value")), .DiscountAmount = Convert.ToDecimal(head("discount_amount")),
                    .DiscountReason = If(Db.Str(head, "discount_reason"), ""),
                    .TaxRate = Convert.ToDecimal(head("tax_rate")), .TaxAmount = Convert.ToDecimal(head("tax_amount")),
                    .Total = Convert.ToDecimal(head("total")),
                    .Downpayment = Convert.ToDecimal(head("downpayment")), .DownpaymentMethod = Db.Str(head, "dp_method"),
                    .DownpaymentRef = Db.Str(head, "dp_ref"), .DownpaymentAt = Db.NullableDate(head, "dp_at"), .BalanceDue = Convert.ToDecimal(head("balance_due")),
                    .PaymentMethod = Db.Str(head, "payment_method"), .ReferenceNo = If(Db.Str(head, "reference_no"), ""),
                    .AmountTendered = Convert.ToDecimal(head("amount_tendered")), .ChangeAmount = Convert.ToDecimal(head("change_amount")),
                    .CashierName = Db.Str(head, "cashier"), .Status = Db.Str(head, "status"), .VoidReason = If(Db.Str(head, "void_reason"), ""),
                    .VoidedAt = Db.NullableDate(head, "voided_at"), .PrintedCount = Db.Int(head, "printed_count")}
                ' Package lines carry the package's inclusions for the receipt's item description.
                Const itemsSql As String =
                    "SELECT ti.item_type, ti.ref_id, ti.description, ti.qty, ti.unit_price, IFNULL(p.inclusions, '') AS inclusions " &
                    "FROM transaction_items ti LEFT JOIN packages p ON ti.item_type = 'Package' AND p.id = ti.ref_id " &
                    "WHERE ti.transaction_id = @id ORDER BY ti.id"
                Using cmd = Db.Command(conn, itemsSql, Nothing, Db.P("@id", id))
                    Using reader = cmd.ExecuteReader()
                        While reader.Read()
                            r.Lines.Add(New BillLine With {
                                .ItemType = reader.GetString(0),
                                .RefId = If(reader.IsDBNull(1), CType(Nothing, Integer?), reader.GetInt32(1)),
                                .Description = reader.GetString(2), .Qty = reader.GetInt32(3), .UnitPrice = reader.GetDecimal(4),
                                .Inclusions = reader.GetString(5)})
                        End While
                    End Using
                End Using
                Return r
            End Using
        End Function

        ''' <summary>Locks the sale row; returns (status, booking id, receipt no, total) or Nothing.</summary>
        Public Shared Function LockForUpdate(conn As MySqlConnection, tx As MySqlTransaction, id As Integer) As Tuple(Of String, Integer, String, Decimal)
            Using cmd = Db.Command(conn, "SELECT status, booking_id, receipt_no, total FROM transactions WHERE id = @id FOR UPDATE", tx, Db.P("@id", id))
                Using reader = cmd.ExecuteReader()
                    If Not reader.Read() Then Return Nothing
                    Return Tuple.Create(reader.GetString(0), reader.GetInt32(1), reader.GetString(2), reader.GetDecimal(3))
                End Using
            End Using
        End Function

        ''' <summary>Adds one to printed_count and returns the new count.</summary>
        Public Shared Function IncrementPrinted(conn As MySqlConnection, tx As MySqlTransaction, id As Integer) As Integer
            Using cmd = Db.Command(conn, "UPDATE transactions SET printed_count = printed_count + 1 WHERE id = @id; " &
                                         "SELECT printed_count FROM transactions WHERE id = @id", tx, Db.P("@id", id))
                Return Db.ConvertValue(Of Integer)(cmd.ExecuteScalar())
            End Using
        End Function

    End Class

End Namespace
