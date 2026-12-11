Option Strict On
Option Explicit On
Option Infer On

Imports System.Globalization
Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.Models
Imports LenSync.UI
Imports LenSync.UI.Controls
Imports LenSync.UI.Dialogs

''' <summary>
''' An "Other" bill line: an extra (prints, frames, rush editing...) with a description and price typed by staff. The
''' description suggests extras billed before (Billing.StartBill loads them): Down arrow, or the "used before" hint,
''' opens the matching ones; picking one fills the description and its last price, which stays editable.
''' </summary>
Public Class OtherItemDialog
    Inherits LsFormDialog

    Private Const RowH As Integer = 86
    Private Const BodyW As Integer = 380
    Private Const MaxRows As Integer = 6

    Private ReadOnly _pastExtras As IReadOnlyList(Of PriceItem)
    Private ReadOnly _txtDesc As New LsTextBox()
    Private ReadOnly _txtPrice As New LsTextBox()
    Private ReadOnly _txtQty As New LsTextBox()
    Private ReadOnly _lblHint As New Label()
    Private _popup As PopupHost
    Private _picked As Boolean

    Public Property Line As BillLine

    ''' <param name="pastExtras">Extras billed before (newest first); Nothing or empty = no suggestions.</param>
    Public Sub New(Optional pastExtras As IReadOnlyList(Of PriceItem) = Nothing)
        MyBase.New("Other item", "Add an extra to the bill", "Prints, frames, rush editing... It's billed at the price you type here.",
                   "Add to bill", "Cancel", BodyW, RowH * 2 - 6)
        _pastExtras = If(pastExtras, New List(Of PriceItem)())
        Dim w = Theme.Dpi(BodyW)
        Dim qtyW = Theme.Dpi(96)
        Place("Description", _txtDesc, 0, 0, w)
        Place("Price (₱)", _txtPrice, 0, RowH, w - qtyW - Theme.Dpi(16))
        Place("Quantity", _txtQty, w - qtyW, RowH, qtyW)
        _txtDesc.MaxLength = 255
        _txtDesc.Placeholder = "e.g. Extra 8R print"
        _txtPrice.Filter = InputFilter.Money
        _txtPrice.MaxLength = 13
        _txtPrice.Placeholder = "e.g. 300.00"
        _txtQty.Filter = InputFilter.Digits
        _txtQty.MaxLength = 3
        _txtQty.Text = "1"

        ' "↓ 4 used before" at the right of the Description label: says suggestions exist and how to open them.
        _lblHint.Font = Theme.Label
        _lblHint.ForeColor = Theme.Slate
        _lblHint.TextAlign = ContentAlignment.BottomRight
        _lblHint.UseMnemonic = False
        _lblHint.Cursor = Cursors.Hand
        _lblHint.Bounds = New Rectangle(w \ 2, 0, w - w \ 2, Theme.LabelBold.Height + Theme.Dpi(4))
        Body.Controls.Add(_lblHint)
        _lblHint.BringToFront()
        If _pastExtras.Count > 0 Then _txtDesc.AccessibleDescription = "Press the Down arrow to choose from extras billed before."

        AddHandler _txtDesc.TextChanged, Sub() UpdateHint()
        AddHandler _txtDesc.InnerTextBox.KeyDown, AddressOf DescKeyDown
        AddHandler _txtDesc.InnerTextBox.Leave, Sub() FillPriceOnExactMatch()
        AddHandler _lblHint.Click, Sub() OpenSuggestions()
        AddHandler _txtPrice.InnerTextBox.Leave, AddressOf FormatPrice
        UpdateHint()
    End Sub

    Private Sub Place(caption As String, box As LsTextBox, x As Integer, y96 As Integer, w As Integer)
        Dim lbl As New Label() With {
            .Text = caption, .Font = Theme.LabelBold, .ForeColor = Theme.Charcoal, .TextAlign = ContentAlignment.BottomLeft,
            .Bounds = New Rectangle(x, Theme.Dpi(y96), w, Theme.LabelBold.Height + Theme.Dpi(4))}
        box.FieldName = caption
        box.Bounds = New Rectangle(x, lbl.Bottom + Theme.Dpi(4), w, Theme.Dpi(40))
        Body.Controls.Add(lbl)
        Body.Controls.Add(box)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtDesc.Focus()
    End Sub

    ' ---------------------------------------------------------------- suggestions
    ''' <summary>Past extras containing the typed text; those that start with it first, then newest first.</summary>
    Private Function Matches() As List(Of PriceItem)
        Dim q = _txtDesc.Text.Trim()
        If q.Length = 0 Then Return _pastExtras.ToList()
        Return _pastExtras.Where(Function(p) p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).
                           OrderBy(Function(p) If(p.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase), 0, 1)).ToList()
    End Function

    Private Sub UpdateHint()
        Dim n = Matches().Count
        _lblHint.Text = If(n = 0, "", $"↓  {n} used before")
        _lblHint.AccessibleName = If(n = 0, "", $"{n} extras used before. Click or press Down to choose.")
    End Sub

    Private Sub DescKeyDown(sender As Object, e As KeyEventArgs)
        If e.KeyCode = Keys.Down OrElse (e.Alt AndAlso e.KeyCode = Keys.Down) OrElse e.KeyCode = Keys.F4 Then
            e.Handled = True
            e.SuppressKeyPress = True
            OpenSuggestions()
        End If
    End Sub

    Private Sub OpenSuggestions()
        If _popup IsNot Nothing OrElse IsBusy Then Return
        Dim found = Matches()
        If found.Count = 0 Then Return
        Dim list As New PopupList(found.Select(Function(p) p.Name).ToList(), found.Select(Function(p) Money.Format(p.Price)).ToList(),
                                  -1, _txtDesc.Width, MaxRows) With {.AccessibleName = "Extras used before"}
        AddHandler list.Picked, Sub(s, index) Pick(found(index))
        _picked = False
        _popup = New PopupHost(list)
        AddHandler _popup.Closed, AddressOf OnPopupClosed
        _popup.Show(_txtDesc, New Point(0, _txtDesc.Height + Theme.Dpi(4)))
        list.Focus()
    End Sub

    Private Sub Pick(item As PriceItem)
        _picked = True
        _txtDesc.Text = item.Name
        _txtPrice.Text = Money.FormatPlain(item.Price)
        Validator.Clear(_txtDesc)
        Validator.Clear(_txtPrice)
        _popup?.Close()
    End Sub

    Private Sub OnPopupClosed(sender As Object, e As ToolStripDropDownClosedEventArgs)
        Dim p = _popup
        _popup = Nothing
        If p IsNot Nothing Then
            RemoveHandler p.Closed, AddressOf OnPopupClosed
            ' Dispose after the close finishes (we're inside its event).
            BeginInvoke(New Action(Sub() p.Dispose()))
        End If
        If IsDisposed Then Return
        ' After a pick the price is the likely next edit (it's only a suggestion); otherwise back to typing.
        If _picked Then
            _txtPrice.Focus()
            _txtPrice.SelectAll()
        Else
            _txtDesc.Focus()
        End If
    End Sub

    ''' <summary>Typing a past extra's exact name fills its last price when the price is still empty.</summary>
    Private Sub FillPriceOnExactMatch()
        If _txtPrice.Text.Trim().Length > 0 Then Return
        Dim q = _txtDesc.Text.Trim()
        Dim hit = _pastExtras.FirstOrDefault(Function(p) String.Equals(p.Name, q, StringComparison.OrdinalIgnoreCase))
        If hit IsNot Nothing Then _txtPrice.Text = Money.FormatPlain(hit.Price)
    End Sub

    Private Sub FormatPrice(sender As Object, e As EventArgs)
        Dim amount As Decimal
        Dim problem As String = Nothing
        If _txtPrice.Text.Trim().Length > 0 AndAlso Money.TryParse(_txtPrice.Text, amount, problem) Then _txtPrice.Text = Money.FormatPlain(amount)
    End Sub

    ' ---------------------------------------------------------------- submit
    Protected Overrides Function OnSubmitAsync() As Task(Of Boolean)
        Validator.ClearAll(Body)
        Dim p = Billing.OtherDescriptionProblem(_txtDesc.Text)
        If p IsNot Nothing Then Validator.SetError(_txtDesc, p)
        Dim price As Decimal
        Dim problem As String = Nothing
        If Not Money.TryParse(_txtPrice.Text, price, problem) Then
            Validator.SetError(_txtPrice, problem)
        ElseIf price <= 0D Then
            Validator.SetError(_txtPrice, "The price must be more than ₱0.00.")
        End If
        Dim qty As Integer
        If Not Integer.TryParse(_txtQty.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, qty) Then qty = 0
        p = Billing.QtyProblem(qty)
        If p IsNot Nothing Then Validator.SetError(_txtQty, p)
        If Validator.HasErrors(Body) Then
            Shake()
            Validator.FocusFirstError(Body)
            Return Task.FromResult(False)
        End If
        Line = New BillLine With {.ItemType = ItemTypes.Other, .Description = _txtDesc.Text.Trim(), .Qty = qty, .UnitPrice = price}
        Return Task.FromResult(True)
    End Function

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _popup?.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
