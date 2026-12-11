Option Strict On
Option Explicit On
Option Infer On

Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.Models
Imports LenSync.UI
Imports LenSync.UI.Controls
Imports LenSync.UI.Dialogs

Namespace Modules.AddService

    ''' <summary>
    ''' Add Service > Bookings (billing-only): approved bookings from the booking system and walk-ins, with a
    ''' payment-based status. Bill now, record a downpayment, or open a booking's status history. Creating, editing and
    ''' cancelling bookings belongs to the booking system.
    ''' </summary>
    Public Class BookingsPage
        Inherits ModulePage

        Private Shared ReadOnly Filters As BookingFilter() = {BookingFilter.Open, BookingFilter.Paid, BookingFilter.Voided, BookingFilter.Cancelled, BookingFilter.All}

        Private ReadOnly _search As New LsTextBox()
        Private ReadOnly _filter As New LsChoice()
        Private ReadOnly _grid As New LsGrid()
        Private ReadOnly _btnBill As New LsButton("Bill now", ButtonVariant.Primary)
        Private ReadOnly _btnDp As New LsButton("Record downpayment", ButtonVariant.Secondary)
        Private ReadOnly _btnHistory As New LsButton("History", ButtonVariant.Secondary)
        Private _bookings As New List(Of Booking)
        Private _busy As Boolean

        Public Sub New()
            MyBase.New("Bookings", "Approved bookings from the booking system and walk-ins. Record downpayments, bill them, and check each booking's history.")
            _search.Placeholder = "Search bookings"
            _search.FieldName = "Search bookings"
            _search.Icon = LineIcon.Search
            _filter.SetItems({"Open", "Fully paid", "Voided", "Cancelled", "All"})
            _filter.AccessibleName = "Show bookings"
            _filter.Width = Theme.Dpi(400)
            _btnBill.FitToText(110)
            _btnDp.FitToText(150)
            _btnHistory.FitToText(90)
            _grid.EmptyText = "No bookings to show."
            _grid.SolidStatuses.Clear()
            _grid.SolidStatuses.Add(BookingStatus.NeedsDownpayment)
            _grid.AddTextColumn("no", "Booking no.", 16)
            _grid.AddTextColumn("customer", "Customer", 20)
            _grid.AddTextColumn("package", "Package", 17)
            _grid.AddTextColumn("schedule", "Schedule", 20)
            _grid.AddTextColumn("dp", "Downpaid", 14, alignRight:=True)
            _grid.AddTextColumn("paidvia", "Paid via", 17)
            ' Cancelled / voided lists show why (the reason is required when closing a booking).
            _grid.AddTextColumn("reason", "Reason", 24)
            ' "Needs downpayment" must fit as a whole pill.
            _grid.AddStatusColumn("status", "Status", 19).MinimumWidth = Theme.Dpi(175)
            Controls.AddRange({_search, _filter, _btnHistory, _btnDp, _btnBill, _grid})

            AddHandler _search.TextChanged, Sub() Fill()
            AddHandler _filter.SelectedIndexChanged, Sub() ReloadQuietly()
            AddHandler _grid.SelectionChanged, Sub() UpdateButtons()
            AddHandler _grid.CellDoubleClick, Sub(s, e) If e.RowIndex >= 0 Then DefaultAction()
            ' Clicking the status pill opens the booking's history.
            AddHandler _grid.CellClick, Sub(s, e)
                                            If e.RowIndex >= 0 AndAlso e.ColumnIndex >= 0 AndAlso _grid.Columns(e.ColumnIndex).Name = "status" Then ShowHistory()
                                        End Sub
            AddHandler _grid.KeyDown, Sub(s, e)
                                          If e.KeyCode = Keys.Enter Then
                                              e.Handled = True
                                              DefaultAction()
                                          End If
                                      End Sub
            AddHandler _btnBill.Click, Sub() BillSelected()
            AddHandler _btnDp.Click, Sub() RecordDownpayment()
            AddHandler _btnHistory.Click, Sub() ShowHistory()
            _filter.SelectedIndex = 0
            UpdateButtons()
        End Sub

        ' Bookings move to Billing/Sales from other tabs, so reload whenever this tab is shown.
        Protected Overrides ReadOnly Property RefreshOnShow As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides Async Function ReloadAsync() As Task
            Dim filter = Filters(Math.Max(0, _filter.SelectedIndex))
            Dim data = Await RunAsync(Function() BookingAdmin.List(filter), "Loading bookings")
            If data Is Nothing Then Return
            _bookings = data
            PerformLayout()   ' the Reason column shows only for closed lists
            Fill()
        End Function

        Private ReadOnly Property ShowsReasons As Boolean
            Get
                Dim f = Filters(Math.Max(0, _filter.SelectedIndex))
                Return f = BookingFilter.Cancelled OrElse f = BookingFilter.Voided
            End Get
        End Property

        Private Async Sub ReloadQuietly()
            If Not IsHandleCreated Then Return
            Await ReloadAsync()
        End Sub

        ''' <summary>"GCash · Ref 1234", "Cash", or "—" (provider only: the column is narrow).</summary>
        Private Shared Function PaidVia(b As Booking) As String
            If b.Downpayment <= 0D OrElse b.DownpaymentMethod.Length = 0 Then Return "—"
            Return b.DownpaymentMethod & If(b.DownpaymentRef.Length > 0, " · Ref " & b.DownpaymentRef, "")
        End Function

        Private Sub Fill(Optional selectId As Integer = 0)
            Dim keepId = If(selectId <> 0, selectId, If(Selected?.Id, 0))
            Dim q = _search.Text.Trim()
            _grid.Rows.Clear()
            For Each b In _bookings
                If q.Length > 0 AndAlso Not (Display.Has(b.CustomerName, q) OrElse Display.Has(b.BookingNo, q) OrElse
                                             Display.Has(b.ContactNo, q) OrElse Display.Has(b.PackageName, q)) Then Continue For
                Dim dp = If(b.Downpayment > 0D, Money.Format(b.Downpayment), "—")
                Dim reason = If(b.ClosedReason.Length > 0, b.ClosedReason, "—")
                Dim i = _grid.Rows.Add(b.BookingNo, b.CustomerName, If(b.PackageName.Length > 0, b.PackageName, "—"),
                                       Display.Schedule(b.ScheduleAt), dp, PaidVia(b), reason, b.DisplayStatus)
                _grid.Rows(i).Tag = b
                _grid.Rows(i).Cells("status").ToolTipText = "Click to see the history"
                If b.ClosedReason.Length > 0 Then
                    Dim closed = If(b.ClosedAt.HasValue, $"{b.Status} {Display.Stamp(b.ClosedAt.Value)}: ", $"{b.Status}: ")
                    _grid.Rows(i).Cells("reason").ToolTipText = closed & b.ClosedReason
                End If
                If b.Downpayment > 0D Then
                    _grid.Rows(i).Cells("paidvia").ToolTipText = PaymentMethods.Describe(b.DownpaymentMethod, b.DownpaymentRef)
                End If
                Dim tip = If(b.Source = BookingSources.WalkIn, "Walk-in", "")
                If b.Notes.Length > 0 Then tip = If(tip.Length > 0, tip & " · ", "") & b.Notes
                If tip.Length > 0 Then _grid.Rows(i).Cells("customer").ToolTipText = tip
            Next
            If keepId <> 0 Then _grid.SelectWhere(Function(t) DirectCast(t, Booking).Id = keepId)
            _grid.EmptyText = If(q.Length > 0, "No bookings match your search.",
                                 If(_filter.SelectedIndex = 0, "No open bookings. Approved bookings from the booking system appear here; walk-ins start in Billing.",
                                    "No bookings to show."))
            UpdateButtons()
        End Sub

        Private ReadOnly Property Selected As Booking
            Get
                Return TryCast(_grid.SelectedItem, Booking)
            End Get
        End Property

        Private Sub UpdateButtons()
            Dim b = Selected
            _btnBill.Enabled = b IsNot Nothing AndAlso b.IsOpen AndAlso Not _busy
            _btnDp.Enabled = b IsNot Nothing AndAlso b.CanTakeDownpayment AndAlso Not _busy
            _btnHistory.Enabled = b IsNot Nothing AndAlso Not _busy
        End Sub

        Protected Overrides Sub LayoutContent(area As Rectangle)
            Dim bottom = LayoutToolbar(area, {_search, _filter}, {_btnBill, _btnDp, _btnHistory}, 150, 320)
            Dim gridTop = bottom + Theme.Dpi(16)
            _grid.Bounds = New Rectangle(area.Left, gridTop, area.Width, Math.Max(0, area.Bottom - gridTop))
            ' Closed lists trade the payment columns for the reason; narrow windows drop Package, then Paid via.
            Dim reasons = ShowsReasons
            _grid.Columns("reason").Visible = reasons
            _grid.Columns("dp").Visible = Not reasons
            _grid.Columns("paidvia").Visible = Not reasons AndAlso area.Width >= Theme.Dpi(900)
            _grid.Columns("package").Visible = area.Width >= Theme.Dpi(If(reasons, 820, 1060))
        End Sub

        ' ---------------------------------------------------------------- actions
        ''' <summary>Enter / double-click: bill an open booking, otherwise show its history.</summary>
        Private Sub DefaultAction()
            Dim b = Selected
            If b Is Nothing Then Return
            If b.IsOpen Then BillSelected() Else ShowHistory()
        End Sub

        Private Async Sub BillSelected()
            Dim b = Selected
            If b Is Nothing OrElse Not b.IsOpen OrElse _busy Then Return
            _busy = True
            UpdateButtons()
            Try
                Await BillingFlow.RunAsync(Me, b.Id)
            Finally
                _busy = False
            End Try
            Await ReloadAsync()
            Fill(b.Id)
        End Sub

        Private Async Sub RecordDownpayment()
            Dim b = Selected
            If b Is Nothing OrElse Not b.CanTakeDownpayment OrElse _busy Then Return
            Using dlg As New DownpaymentDialog(b)
                If dlg.ShowCard() <> DialogResult.OK Then Return
            End Using
            AppEvents.RaiseSalesChanged()
            Await ReloadAsync()
            Fill(b.Id)
            Toast.Show($"Downpayment recorded for {b.BookingNo}.", ToastKind.Success)
        End Sub

        Private Async Sub ShowHistory()
            Dim b = Selected
            If b Is Nothing OrElse _busy Then Return
            Dim id = b.Id
            Dim steps = Await RunAsync(Function() BookingAdmin.History(id), "Loading history")
            If steps Is Nothing Then Return
            Using dlg As New BookingHistoryDialog(b, steps)
                dlg.ShowCard()
            End Using
        End Sub

    End Class

End Namespace
