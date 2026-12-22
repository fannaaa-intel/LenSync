Option Strict On
Option Explicit On
Option Infer On

Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.Models
Imports LenSync.UI
Imports LenSync.UI.Controls
Imports LenSync.UI.Dialogs

''' <summary>
''' Bookings > Record downpayment, on an Approved booking that has none yet: amount (up to the package price), paid via
''' Cash | E-Payment (GCash / Maya) and, for e-payments, the reference no.
''' </summary>
Public Class DownpaymentDialog
    Inherits LsFormDialog

    Private Const RowH As Integer = 86
    Private Const BodyW As Integer = 400

    Private ReadOnly _booking As Booking
    Private ReadOnly _txtAmount As New LsTextBox()
    Private ReadOnly _method As New LsChoice()
    Private ReadOnly _provider As New LsChoice()
    Private ReadOnly _lblRef As Label
    Private ReadOnly _txtRef As New LsTextBox()

    Public Sub New(booking As Booking)
        MyBase.New("Record downpayment", booking.BookingNo,
                   $"{booking.CustomerName} · {If(booking.PackageName.Length > 0, booking.PackageName, "No package")} {Money.Format(booking.PackagePrice)}",
                   "Save downpayment", "Cancel", BodyW, RowH * 2 - 6, Theme.TitleLarge)
        _booking = booking
        Dim w = Theme.Dpi(BodyW)
        Dim half = (w - Theme.Dpi(10)) \ 2

        Dim lblAmount = MakeLabel("Amount (₱)", 0)
        Body.Controls.Add(lblAmount)
        Dim lblMax As New Label() With {
            .Text = $"Up to {Money.Format(booking.PackagePrice)}", .Font = Theme.Label, .ForeColor = Theme.Slate,
            .TextAlign = ContentAlignment.BottomRight, .Bounds = New Rectangle(w \ 3, lblAmount.Top, w - w \ 3, lblAmount.Height)}
        Body.Controls.Add(lblMax)
        lblMax.BringToFront()
        _txtAmount.FieldName = "Amount"
        _txtAmount.Filter = InputFilter.Money
        _txtAmount.MaxLength = 13
        _txtAmount.Placeholder = "e.g. 500.00"
        _txtAmount.Bounds = New Rectangle(0, lblAmount.Bottom + Theme.Dpi(4), w, Theme.Dpi(40))
        Body.Controls.Add(_txtAmount)

        Dim lblMethod = MakeLabel("Paid via", RowH)
        Body.Controls.Add(lblMethod)
        _method.SetItems(PaymentMethods.Choices)
        _method.AccessibleName = "Paid via"
        _method.Bounds = New Rectangle(0, lblMethod.Bottom + Theme.Dpi(4), half, Theme.Dpi(40))
        _provider.SetItems(PaymentMethods.Providers)
        _provider.AccessibleName = "E-Payment provider"
        _provider.Bounds = New Rectangle(w - half, _method.Top, half, Theme.Dpi(40))
        _provider.Visible = False
        Body.Controls.AddRange({_method, _provider})

        _lblRef = MakeLabel("Reference no.", RowH * 2)
        Body.Controls.Add(_lblRef)
        _txtRef.FieldName = "Reference number"
        _txtRef.MaxLength = 40
        _txtRef.Placeholder = "From the GCash / Maya receipt"
        _txtRef.Bounds = New Rectangle(0, _lblRef.Bottom + Theme.Dpi(4), w, Theme.Dpi(40))
        Body.Controls.Add(_txtRef)

        AddHandler _method.SelectedIndexChanged, Sub() OnMethodChanged()
        AddHandler _provider.SelectedIndexChanged, Sub() OnMethodChanged()
        AddHandler _txtAmount.InnerTextBox.Leave, AddressOf FormatAmount
        _provider.SelectedIndex = 0
        _method.SelectedIndex = 0
        OnMethodChanged()
    End Sub

    Private Function MakeLabel(caption As String, y96 As Integer) As Label
        Return New Label() With {
            .Text = caption, .Font = Theme.LabelBold, .ForeColor = Theme.Charcoal, .TextAlign = ContentAlignment.BottomLeft,
            .Bounds = New Rectangle(0, Theme.Dpi(y96), Theme.Dpi(BodyW), Theme.LabelBold.Height + Theme.Dpi(4))}
    End Function

    ''' <summary>The stored method: Cash, or the chosen E-Payment provider (GCash / Maya).</summary>
    Private ReadOnly Property Method As String
        Get
            Select Case _method.SelectedIndex
                Case 0 : Return PaymentMethods.Cash
                Case 1 : Return If(_provider.SelectedIndex >= 0, PaymentMethods.Providers(_provider.SelectedIndex), "")
                Case Else : Return ""
            End Select
        End Get
    End Property

    Private Sub OnMethodChanged()
        Dim ewallet = PaymentMethods.IsEWallet(Method)
        _provider.Visible = _method.SelectedIndex = 1
        _lblRef.Text = If(ewallet, $"{Method} reference no.", "Reference no.")
        _lblRef.Visible = ewallet
        _txtRef.Visible = ewallet
        Validator.Clear(_method)
        Validator.Clear(_txtRef)
        SetBodyHeight(If(ewallet, RowH * 3 - 6, RowH * 2 - 6))
    End Sub

    Private Sub FormatAmount(sender As Object, e As EventArgs)
        Dim amount As Decimal
        Dim problem As String = Nothing
        ' Reformatting changes the text, which would clear a shown error before the user fixed it.
        If Validator.HasErrors(_txtAmount) Then Return
        If _txtAmount.Text.Trim().Length = 0 OrElse Not Money.TryParse(_txtAmount.Text, amount, problem) Then Return
        Dim formatted = Money.FormatPlain(amount)
        If formatted <> _txtAmount.Text Then _txtAmount.Text = formatted
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtAmount.Focus()
    End Sub

    Protected Overrides Async Function OnSubmitAsync() As Task(Of Boolean)
        Validator.ClearAll(Body)
        Dim amount As Decimal
        Dim problem As String = Nothing
        If _txtAmount.Text.Trim().Length = 0 Then
            Validator.SetError(_txtAmount, "Enter the amount received.")
        ElseIf Not Money.TryParse(_txtAmount.Text, amount, problem) Then
            Validator.SetError(_txtAmount, problem)
        Else
            Dim p = BookingAdmin.DownpaymentProblem(amount, _booking.PackagePrice)
            If p IsNot Nothing Then Validator.SetError(_txtAmount, p)
        End If
        Dim m = Method
        If m.Length = 0 Then Validator.SetError(_method, "Choose how the downpayment was paid.")
        If PaymentMethods.IsEWallet(m) Then
            Dim p = BookingAdmin.ReferenceProblem(_txtRef.Text)
            If p IsNot Nothing Then Validator.SetError(_txtRef, p)
        End If
        If Validator.HasErrors(Body) Then
            Shake()
            Validator.FocusFirstError(Body)
            Return False
        End If

        ' It's money: confirm before saving (the safe option is focused).
        Dim describe = PaymentMethods.Describe(m, If(PaymentMethods.IsEWallet(m), BookingAdmin.NormalizeReference(_txtRef.Text), ""))
        If Not LsDialog.Confirm($"Record a {Money.Format(amount)} downpayment ({describe}) for {_booking.BookingNo}? It can't be changed afterwards.",
                                "Record downpayment", "Record", "Go back") Then Return False

        Dim req As New DownpaymentRequest With {.BookingId = _booking.Id, .Amount = amount, .Method = m, .ReferenceNo = _txtRef.Text}
        SetBusy(True, "Saving...")
        Dim result = Await Task.Run(Function() BookingAdmin.RecordDownpayment(req))
        SetBusy(False)
        If FormErrors.IsReusedReference(result) Then
            If Not FormErrors.ConfirmReusedReference(result) Then
                _txtRef.Focus()
                Return False
            End If
            req.AllowReusedReference = True
            SetBusy(True, "Saving...")
            result = Await Task.Run(Function() BookingAdmin.RecordDownpayment(req))
            SetBusy(False)
        End If
        Dim fields As New Dictionary(Of String, Control) From {{"amount", _txtAmount}, {"method", _method}, {"reference", _txtRef}}
        If FormErrors.Show(result, fields) Then
            Shake()
            Return False
        End If
        Return True
    End Function

End Class
