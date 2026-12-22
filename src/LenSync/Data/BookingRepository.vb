Option Strict On
Option Explicit On
Option Infer On

Imports System.Data
Imports MySql.Data.MySqlClient
Imports LenSync.Core
Imports LenSync.Models

Namespace Data

    ''' <summary>
    ''' SQL for bookings. The booking system writes bookings; LENSYNC reads them from Approved on (Pending rows are the
    ''' booking system's and are never selected), records downpayments, creates walk-ins and closes bills. Rows are
    ''' never deleted. Methods that take a connection and transaction run inside the caller's save.
    ''' </summary>
    Public NotInheritable Class BookingRepository

        Private Sub New()
        End Sub

        Private Const SelectSql As String =
            "SELECT b.id, b.booking_no, b.customer_name, IFNULL(b.contact_no, '') AS contact_no, " &
            "IFNULL(b.customer_email, '') AS customer_email, b.package_id, IFNULL(p.name, '') AS package_name, " &
            "IFNULL(p.price, 0) AS package_price, b.schedule_at, b.downpayment, IFNULL(b.downpayment_method, '') AS downpayment_method, " &
            "IFNULL(b.downpayment_ref, '') AS downpayment_ref, " &
            "IF(b.downpayment > 0, IFNULL(b.downpayment_at, b.created_at), NULL) AS downpayment_at, b.status, IFNULL(b.notes, '') AS notes, " &
            "IFNULL(b.closed_reason, '') AS closed_reason, b.closed_at, b.source, b.created_at " &
            "FROM bookings b LEFT JOIN packages p ON p.id = b.package_id WHERE b.is_active = 1 AND b.status <> 'Pending'"

        ''' <summary>Most rows a list loads at once. A search on a longer list asks the database again.</summary>
        Public Const ListLimit As Integer = 1000

        ''' <summary>
        ''' Bookings for the list. Open (to bill) comes soonest first; history comes newest first.
        ''' <paramref name="search"/> (optional) matches the customer, booking no., contact no., package or downpayment reference.
        ''' </summary>
        Public Shared Function List(filter As BookingFilter, Optional search As String = "") As List(Of Booking)
            Dim where As String
            Dim order = "b.schedule_at DESC, b.id DESC"
            Select Case filter
                Case BookingFilter.Open
                    where = " AND b.status = 'Approved'"
                    order = "b.schedule_at ASC, b.id ASC"
                Case BookingFilter.Paid : where = " AND b.status = 'Paid'"
                Case BookingFilter.Cancelled : where = " AND b.status = 'Cancelled'"
                Case BookingFilter.Voided : where = " AND b.status = 'Voided'"
                Case Else : where = ""
            End Select
            Dim params As New List(Of MySqlParameter)
            If Not String.IsNullOrWhiteSpace(search) Then
                where &= " AND (b.customer_name LIKE @q OR b.booking_no LIKE @q OR b.contact_no LIKE @q OR p.name LIKE @q OR b.downpayment_ref LIKE @q)"
                params.Add(Db.P("@q", Db.LikeText(search)))
            End If
            Return Db.Query($"{SelectSql}{where} ORDER BY {order} LIMIT {ListLimit}", params.ToArray()).Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
        End Function

        ''' <summary>Approved bookings waiting for payment, soonest shoot first.</summary>
        Public Shared Function ListApproved() As List(Of Booking)
            Return Db.Query($"{SelectSql} AND b.status = 'Approved' ORDER BY b.schedule_at ASC, b.id ASC LIMIT 1000").
                Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
        End Function

        ''' <summary>Bookings scheduled on <paramref name="day"/> (cancelled/voided left out), earliest first.</summary>
        Public Shared Function ListForDay(day As Date) As List(Of Booking)
            Return Db.Query($"{SelectSql} AND b.status NOT IN ('Cancelled', 'Voided') AND b.schedule_at >= @from AND b.schedule_at < @to ORDER BY b.schedule_at, b.id",
                            Db.P("@from", day.Date), Db.P("@to", day.Date.AddDays(1))).
                Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
        End Function

        Public Shared Function GetById(id As Integer) As Booking
            Dim t = Db.Query($"{SelectSql} AND b.id = @id", Db.P("@id", id))
            Return If(t.Rows.Count = 0, Nothing, Map(t.Rows(0)))
        End Function

        ''' <summary>Locks the booking row until the caller's transaction ends, then reads it (Nothing for Pending rows).</summary>
        Public Shared Function GetForUpdate(conn As MySqlConnection, tx As MySqlTransaction, id As Integer) As Booking
            ' Lock only the bookings row (MariaDB has no FOR UPDATE OF), then read it with its package.
            Using cmd = Db.Command(conn, "SELECT id FROM bookings WHERE id = @id AND is_active = 1 FOR UPDATE", tx, Db.P("@id", id))
                If cmd.ExecuteScalar() Is Nothing Then Return Nothing
            End Using
            Using cmd = Db.Command(conn, $"{SelectSql} AND b.id = @id", tx, Db.P("@id", id))
                Using reader = cmd.ExecuteReader()
                    Dim table As New DataTable()
                    table.Load(reader)
                    Return If(table.Rows.Count = 0, Nothing, Map(table.Rows(0)))
                End Using
            End Using
        End Function

        Private Shared Function Map(r As DataRow) As Booking
            Return New Booking With {
                .Id = Db.Int(r, "id"), .BookingNo = Db.Str(r, "booking_no"), .CustomerName = Db.Str(r, "customer_name"),
                .ContactNo = Db.Str(r, "contact_no"), .CustomerEmail = Db.Str(r, "customer_email"),
                .PackageId = If(TypeOf r("package_id") Is DBNull, CType(Nothing, Integer?), Db.Int(r, "package_id")),
                .PackageName = Db.Str(r, "package_name"), .PackagePrice = Convert.ToDecimal(r("package_price")),
                .ScheduleAt = Convert.ToDateTime(r("schedule_at")), .Downpayment = Convert.ToDecimal(r("downpayment")),
                .DownpaymentMethod = Db.Str(r, "downpayment_method"), .DownpaymentRef = Db.Str(r, "downpayment_ref"),
                .DownpaymentAt = Db.NullableDate(r, "downpayment_at"),
                .Status = Db.Str(r, "status"), .Source = Db.Str(r, "source"), .Notes = Db.Str(r, "notes"),
                .ClosedReason = Db.Str(r, "closed_reason"), .ClosedAt = Db.NullableDate(r, "closed_at"),
                .CreatedAt = Convert.ToDateTime(r("created_at"))}
        End Function

        ''' <summary>True if any booking (hidden and Pending ones too) already has this number.</summary>
        Public Shared Function NumberExists(conn As MySqlConnection, tx As MySqlTransaction, bookingNo As String) As Boolean
            Using cmd = Db.Command(conn, "SELECT 1 FROM bookings WHERE booking_no = @no LIMIT 1", tx, Db.P("@no", bookingNo))
                Return cmd.ExecuteScalar() IsNot Nothing
            End Using
        End Function

        ''' <summary>A walk-in: an Approved booking for right now, no downpayment, source Walk-in. Returns the id.</summary>
        Public Shared Function InsertWalkIn(conn As MySqlConnection, tx As MySqlTransaction, bookingNo As String, customerName As String,
                                            contactNo As String, packageId As Integer, createdBy As Integer) As Integer
            Const sql As String =
                "INSERT INTO bookings (booking_no, customer_name, contact_no, package_id, schedule_at, status, source, created_by) " &
                "VALUES (@no, @name, @contact, @pkg, NOW(), 'Approved', 'Walk-in', @by); SELECT LAST_INSERT_ID();"
            Using cmd = Db.Command(conn, sql, tx, Db.P("@no", bookingNo), Db.P("@name", customerName), Db.P("@contact", NullIfEmpty(contactNo)),
                                   Db.P("@pkg", packageId), Db.P("@by", createdBy))
                Return Db.ConvertValue(Of Integer)(cmd.ExecuteScalar())
            End Using
        End Function

        ''' <summary>Records the downpayment on an Approved booking that has none yet. False if that's no longer the case.</summary>
        Public Shared Function RecordDownpayment(conn As MySqlConnection, tx As MySqlTransaction, id As Integer, amount As Decimal,
                                                 method As String, reference As String) As Boolean
            Const sql As String =
                "UPDATE bookings SET downpayment = @dp, downpayment_method = @dpm, downpayment_ref = @dpr, downpayment_at = NOW() " &
                "WHERE id = @id AND is_active = 1 AND status = 'Approved' AND downpayment = 0"
            Using cmd = Db.Command(conn, sql, tx, Db.P("@dp", amount), Db.P("@dpm", method), Db.P("@dpr", NullIfEmpty(reference)), Db.P("@id", id))
                Return cmd.ExecuteNonQuery() = 1
            End Using
        End Function

        ''' <summary>Changes the status; <paramref name="note"/> (optional) is appended to the notes on a new line.</summary>
        Public Shared Sub SetStatus(conn As MySqlConnection, tx As MySqlTransaction, id As Integer, status As String, Optional note As String = Nothing)
            Const sql As String =
                "UPDATE bookings SET status = @status, notes = IF(@note IS NULL, notes, CONCAT_WS('\n', NULLIF(notes, ''), @note)) WHERE id = @id"
            Using cmd = Db.Command(conn, sql, tx, Db.P("@status", status), Db.P("@note", note), Db.P("@id", id))
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>Closes a booking as Voided (or Cancelled on old rows), recording why, by whom and when.</summary>
        Public Shared Sub Close(conn As MySqlConnection, tx As MySqlTransaction, id As Integer, status As String, reason As String, userId As Integer)
            Const sql As String =
                "UPDATE bookings SET status = @status, closed_reason = @reason, closed_by = @by, closed_at = NOW() WHERE id = @id"
            Using cmd = Db.Command(conn, sql, tx, Db.P("@status", status), Db.P("@reason", reason), Db.P("@by", userId), Db.P("@id", id))
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        ' ---------------------------------------------------------------- status history (read-only)
        ''' <summary>
        ''' Staff names for the timeline: who created and who closed the booking, and who recorded the downpayment (the
        ''' latest DOWNPAYMENT audit entry; downpayments taken before Dec 2026 were saved with the booking, so they fall
        ''' back to its creator). Nothing if the booking doesn't exist.
        ''' </summary>
        Public Shared Function HistoryPeople(id As Integer) As DataRow
            Const sql As String =
                "SELECT IFNULL(uc.full_name, '') AS created_by_name, IFNULL(ux.full_name, '') AS closed_by_name, " &
                "IFNULL((SELECT u.full_name FROM audit_logs a JOIN users u ON u.id = a.user_id " &
                "        WHERE a.entity = 'bookings' AND a.entity_id = b.id AND a.action = 'DOWNPAYMENT' ORDER BY a.id DESC LIMIT 1), " &
                "       IFNULL(uc.full_name, '')) AS downpayment_by_name " &
                "FROM bookings b LEFT JOIN users uc ON uc.id = b.created_by LEFT JOIN users ux ON ux.id = b.closed_by WHERE b.id = @id"
            Dim t = Db.Query(sql, Db.P("@id", id))
            Return If(t.Rows.Count = 0, Nothing, t.Rows(0))
        End Function

        ''' <summary>The booking's receipts, oldest first (Completed, and Voided ones from before 2026-11-24).</summary>
        Public Shared Function HistoryReceipts(id As Integer) As DataTable
            Const sql As String =
                "SELECT t.receipt_no, t.created_at, t.total, t.balance_due, t.payment_method, IFNULL(t.reference_no, '') AS reference_no, " &
                "t.status, IFNULL(t.void_reason, '') AS void_reason, t.voided_at, IFNULL(u.full_name, '') AS cashier, " &
                "IFNULL(v.full_name, '') AS voided_by_name " &
                "FROM transactions t LEFT JOIN users u ON u.id = t.cashier_id LEFT JOIN users v ON v.id = t.voided_by " &
                "WHERE t.booking_id = @id ORDER BY t.created_at, t.id"
            Return Db.Query(sql, Db.P("@id", id))
        End Function

        Private Shared Function NullIfEmpty(value As String) As Object
            Return If(String.IsNullOrEmpty(value), Nothing, value)
        End Function

    End Class

End Namespace
