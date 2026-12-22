Option Strict On
Option Explicit On
Option Infer On

Imports System.Data
Imports System.Globalization
Imports System.Text.RegularExpressions
Imports LenSync.Data
Imports LenSync.Models

Namespace Core

    ''' <summary>
    ''' Add Service > Bookings in the billing-only system: list approved bookings, record a downpayment, create a walk-in
    ''' bill and show a booking's status history. Creating, scheduling and cancelling bookings belongs to the separate
    ''' booking system. Every action re-checks ADD_SERVICE and writes its audit entry in the same DB transaction.
    ''' </summary>
    Public NotInheritable Class BookingAdmin

        Private Sub New()
        End Sub

        Private Shared ReadOnly ContactPattern As New Regex("^[0-9+()\- ]{7,20}$")
        Private Shared ReadOnly ReferencePattern As New Regex("^[A-Z0-9-]{6,30}$")
        Private Shared ReadOnly PH As CultureInfo = CultureInfo.GetCultureInfo("en-PH")

        ' ================================================================ validation (also used by the dialogs)
        Public Shared Function CustomerNameProblem(name As String) As String
            name = If(name, "").Trim()
            If name.Length < 2 Then Return "Enter the customer's name."
            If name.Length > 120 Then Return "Use at most 120 characters."
            Return Nothing
        End Function

        Public Shared Function ContactProblem(contact As String) As String
            contact = If(contact, "").Trim()
            If contact.Length = 0 Then Return "Enter a contact number."
            If Not ContactPattern.IsMatch(contact) OrElse contact.Count(AddressOf Char.IsDigit) < 7 Then
                Return "Use a phone number, e.g. 0917 123 4567."
            End If
            Return Nothing
        End Function

        ''' <summary>Error key of "this reference number is already recorded": the screen asks, then sends AllowReusedReference.</summary>
        Public Const ReusedReferenceKey As String = "reusedReference"

        Public Shared Function ReusedReferenceMessage(method As String, reference As String, usedOn As String) As String
            Return $"{method} reference {reference} is already recorded on {usedOn}. Every {method} payment has its own number, so check the customer's receipt first."
        End Function

        ''' <summary>E-wallet reference numbers: letters, digits and dashes (spaces are removed), 6-30 characters.</summary>
        Public Shared Function NormalizeReference(reference As String) As String
            Return If(reference, "").Replace(" ", "").Trim().ToUpperInvariant()
        End Function

        Public Shared Function ReferenceProblem(reference As String) As String
            Dim r = NormalizeReference(reference)
            If r.Length = 0 Then Return "Enter the reference number from the GCash/Maya receipt."
            If Not ReferencePattern.IsMatch(r) Then Return "Use 6-30 letters or numbers from the e-wallet receipt."
            Return Nothing
        End Function

        Public Shared Function ReasonProblem(reason As String) As String
            reason = If(reason, "").Trim()
            If reason.Length < 3 Then Return "Enter a short reason."
            If reason.Length > 255 Then Return "Use at most 255 characters."
            Return Nothing
        End Function

        ''' <summary>A downpayment: more than zero and not more than the package price.</summary>
        Public Shared Function DownpaymentProblem(amount As Decimal, packagePrice As Decimal) As String
            If amount <= 0D OrElse amount > Money.MaxAmount Then Return "Enter the amount received."
            If amount > packagePrice Then Return $"Can't exceed the package price ({Money.Format(packagePrice)})."
            Return Nothing
        End Function

        ' ================================================================ queries
        ''' <summary>Most rows the Bookings and Sales lists load at once.</summary>
        Public Const ListLimit As Integer = BookingRepository.ListLimit

        Public Shared Function List(filter As BookingFilter, Optional search As String = "") As List(Of Booking)
            Session.Demand(Permissions.AddService)
            Return BookingRepository.List(filter, search)
        End Function

        ''' <summary>Packages a walk-in can be billed for (active ones).</summary>
        Public Shared Function ActivePackages() As List(Of PriceItem)
            Session.Demand(Permissions.AddService)
            Return PriceItemRepository.List().Where(Function(p) p.IsActive).ToList()
        End Function

        ' ================================================================ walk-in
        ''' <summary>
        ''' Billing > Walk-in bill: creates an Approved booking (source Walk-in, scheduled now, no downpayment) so it can be
        ''' billed right away. Value = the new booking id.
        ''' </summary>
        Public Shared Function CreateWalkIn(customerName As String, contactNo As String, packageId As Integer?) As AdminResult
            Session.Demand(Permissions.AddService)
            customerName = If(customerName, "").Trim()
            contactNo = If(contactNo, "").Trim()
            Dim result As New AdminResult()
            Dim p = CustomerNameProblem(customerName) : If p IsNot Nothing Then result.AddError("name", p)
            p = ContactProblem(contactNo) : If p IsNot Nothing Then result.AddError("contact", p)
            Dim package As PriceItem = Nothing
            If Not packageId.HasValue Then
                result.AddError("package", "Choose a package.")
            Else
                package = PriceItemRepository.GetById(packageId.Value)
                If package Is Nothing OrElse Not package.IsActive Then result.AddError("package", "That package is no longer offered. Choose another.")
            End If
            If Not result.Ok Then Return result

            Dim newId = Db.InTransaction(Of Integer)(
                Function(conn, tx)
                    ' The booking system writes its own rows to this table: skip any number it already used.
                    Dim no = Db.NextDocumentNo(conn, tx, "BK", 4)
                    While BookingRepository.NumberExists(conn, tx, no)
                        no = Db.NextDocumentNo(conn, tx, "BK", 4)
                    End While
                    Dim id = BookingRepository.InsertWalkIn(conn, tx, no, customerName, contactNo, package.Id, Session.CurrentUserId)
                    AuditLog.Write(conn, tx, AuditActions.WalkInCreate, "bookings", id,
                                   $"{no} walk-in for {customerName}: {package.Name} ({Money.Format(package.Price)})")
                    Return id
                End Function)
            Return AdminResult.Success(newId)
        End Function

        ' ================================================================ downpayment
        ''' <summary>
        ''' Records the downpayment on an Approved booking that has none yet: amount (up to the package price), method and,
        ''' for e-payments, the reference no. One DB transaction with the audit entry.
        ''' </summary>
        Public Shared Function RecordDownpayment(req As DownpaymentRequest) As AdminResult
            Session.Demand(Permissions.AddService)
            If req Is Nothing Then Return AdminResult.Fail("", "Nothing to save.")
            Dim method = If(req.Method, "")
            Dim reference = If(PaymentMethods.IsEWallet(method), NormalizeReference(req.ReferenceNo), "")
            Dim booking = BookingRepository.GetById(req.BookingId)
            If booking Is Nothing Then Return AdminResult.Fail("", "This booking no longer exists.")

            Dim result As New AdminResult()
            Dim p = DownpaymentProblem(req.Amount, booking.PackagePrice) : If p IsNot Nothing Then result.AddError("amount", p)
            If Not PaymentMethods.All.Contains(method) Then
                result.AddError("method", "Choose how the downpayment was paid.")
            ElseIf PaymentMethods.IsEWallet(method) Then
                p = ReferenceProblem(reference) : If p IsNot Nothing Then result.AddError("reference", p)
            End If
            If Not result.Ok Then Return result

            Return Db.InTransaction(Of AdminResult)(
                Function(conn, tx)
                    Dim current = BookingRepository.GetForUpdate(conn, tx, req.BookingId)
                    If current Is Nothing Then Return AdminResult.Fail("", "This booking no longer exists.")
                    If Not current.IsOpen Then Return AdminResult.Fail("", $"This booking is {current.DisplayStatus.ToLowerInvariant()}, so it can't take a downpayment.")
                    If current.Downpayment > 0D Then Return AdminResult.Fail("", "A downpayment was already recorded on this booking. Refresh the list.")
                    ' The package price is re-checked under the lock (it may have changed since the dialog opened).
                    If req.Amount > current.PackagePrice Then Return AdminResult.Fail("amount", $"Can't exceed the package price ({Money.Format(current.PackagePrice)}).")
                    Dim reusedOn = TransactionRepository.ReferenceUsedOn(conn, tx, method, reference)
                    If reusedOn.Length > 0 AndAlso Not req.AllowReusedReference Then
                        Return AdminResult.Fail(ReusedReferenceKey, ReusedReferenceMessage(method, reference, reusedOn))
                    End If
                    If Not BookingRepository.RecordDownpayment(conn, tx, current.Id, req.Amount, method, reference) Then
                        Return AdminResult.Fail("", "Someone else just changed this booking. Refresh the list and check it.")
                    End If
                    AuditLog.Write(conn, tx, AuditActions.Downpayment, "bookings", current.Id,
                                   $"{current.BookingNo} ({current.CustomerName}): downpayment {Money.Format(req.Amount)} via {method}" &
                                   If(reference.Length > 0, $" (ref {reference})", "") & $" of {Money.Format(current.PackagePrice)}" &
                                   If(reusedOn.Length > 0, $". Reference number already used on {reusedOn}, recorded anyway", ""))
                    Return AdminResult.Success(current.Id)
                End Function)
        End Function

        ' ================================================================ status history
        ''' <summary>
        ''' The booking's timeline, oldest first, built from bookings, transactions and audit_logs: received (approved or
        ''' walk-in) -> downpayment -> final payment, or voided/cancelled with the reason. Nothing if it doesn't exist.
        ''' </summary>
        Public Shared Function History(bookingId As Integer) As List(Of HistoryStep)
            Session.Demand(Permissions.AddService)
            Dim b = BookingRepository.GetById(bookingId)
            Dim people = BookingRepository.HistoryPeople(bookingId)
            If b Is Nothing OrElse people Is Nothing Then Return Nothing
            Dim steps As New List(Of HistoryStep)

            Dim walkIn = b.Source = BookingSources.WalkIn
            steps.Add(New HistoryStep With {
                .At = b.CreatedAt,
                .Title = If(walkIn, "Walk-in created", "Approved booking received"),
                .Detail = $"{If(b.PackageName.Length > 0, b.PackageName, "No package")} · {Money.Format(b.PackagePrice)}" &
                          If(walkIn, "", $" · shoot {FormatWhen(b.ScheduleAt)}"),
                .By = If(walkIn, Db.Str(people, "created_by_name"), "Booking system")})

            If b.Downpayment > 0D Then
                steps.Add(New HistoryStep With {
                    .At = b.DownpaymentAt, .Title = "Downpayment",
                    .Detail = $"{Money.Format(b.Downpayment)} · {PaymentMethods.Describe(b.DownpaymentMethod, b.DownpaymentRef)}",
                    .By = Db.Str(people, "downpayment_by_name")})
            End If

            For Each r In BookingRepository.HistoryReceipts(bookingId).Rows.Cast(Of DataRow)()
                Dim receiptNo = Db.Str(r, "receipt_no")
                steps.Add(New HistoryStep With {
                    .At = Convert.ToDateTime(r("created_at")), .Title = "Final payment",
                    .Detail = $"{Money.Format(Convert.ToDecimal(r("balance_due")))} · " &
                              $"{PaymentMethods.Describe(Db.Str(r, "payment_method"), Db.Str(r, "reference_no"))} · Receipt {receiptNo} " &
                              $"(total {Money.Format(Convert.ToDecimal(r("total")))})",
                    .By = Db.Str(r, "cashier")})
                If Db.Str(r, "status") = "Voided" Then
                    steps.Add(New HistoryStep With {
                        .At = Db.NullableDate(r, "voided_at"), .Title = "Receipt voided",
                        .Detail = $"{receiptNo}. Reason: {Db.Str(r, "void_reason")}", .By = Db.Str(r, "voided_by_name")})
                End If
            Next

            If b.Status = BookingStatus.Voided OrElse b.Status = BookingStatus.Cancelled Then
                steps.Add(New HistoryStep With {
                    .At = b.ClosedAt, .Title = If(b.Status = BookingStatus.Voided, "Bill voided", "Booking cancelled"),
                    .Detail = If(b.ClosedReason.Length > 0, "Reason: " & b.ClosedReason, "No reason on record"),
                    .By = Db.Str(people, "closed_by_name")})
            End If
            Return steps
        End Function

        Friend Shared Function FormatWhen(d As DateTime) As String
            Return d.ToString("MMM d, yyyy h:mm tt", PH)
        End Function

    End Class

End Namespace
