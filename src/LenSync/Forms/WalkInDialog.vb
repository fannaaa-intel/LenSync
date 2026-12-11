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
''' Billing > Walk-in bill: a customer who came in without a booking. Saves an Approved booking (source Walk-in) for
''' right now; the caller opens the bill for it straight away.
''' </summary>
Public Class WalkInDialog
    Inherits LsFormDialog

    Private Const RowH As Integer = 86
    Private Const BodyW As Integer = 400

    Private ReadOnly _packages As List(Of PriceItem)
    Private ReadOnly _txtName As New LsTextBox()
    Private ReadOnly _txtContact As New LsTextBox()
    Private ReadOnly _package As New LsSelect()

    ''' <summary>The new booking's id (after OK).</summary>
    Public Property SavedId As Integer

    Public Sub New(packages As List(Of PriceItem))
        MyBase.New("Walk-in bill", "New walk-in", "For a customer without a booking. The bill opens right after this.",
                   "Continue to bill", "Cancel", BodyW, RowH * 3 - 6)
        _packages = packages
        Place("Customer name", _txtName, 0)
        Place("Contact number", _txtContact, 1)
        Place("Package", _package, 2)
        _txtName.MaxLength = 120
        _txtName.Placeholder = "e.g. Maria Santos"
        _txtContact.MaxLength = 20
        _txtContact.Filter = InputFilter.Phone
        _txtContact.Placeholder = "e.g. 0917 123 4567"
        _package.Placeholder = "Choose a package"
        _package.SetItems(_packages.Select(Function(p) p.Name), _packages.Select(Function(p) Money.Format(p.Price)))
    End Sub

    Private Sub Place(caption As String, field As Control, row As Integer)
        Dim w = Theme.Dpi(BodyW)
        Dim lbl As New Label() With {
            .Text = caption, .Font = Theme.LabelBold, .ForeColor = Theme.Charcoal, .TextAlign = ContentAlignment.BottomLeft,
            .Bounds = New Rectangle(0, Theme.Dpi(RowH * row), w, Theme.LabelBold.Height + Theme.Dpi(4))}
        field.Bounds = New Rectangle(0, lbl.Bottom + Theme.Dpi(4), w, Theme.Dpi(40))
        field.AccessibleName = caption
        Dim box = TryCast(field, LsTextBox)
        If box IsNot Nothing Then box.FieldName = caption
        Body.Controls.Add(lbl)
        Body.Controls.Add(field)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtName.Focus()
    End Sub

    Protected Overrides Async Function OnSubmitAsync() As Task(Of Boolean)
        Validator.ClearAll(Body)
        Dim p = BookingAdmin.CustomerNameProblem(_txtName.Text)
        If p IsNot Nothing Then Validator.SetError(_txtName, p)
        p = BookingAdmin.ContactProblem(_txtContact.Text)
        If p IsNot Nothing Then Validator.SetError(_txtContact, p)
        Dim package = If(_package.SelectedIndex >= 0, _packages(_package.SelectedIndex), Nothing)
        If package Is Nothing Then Validator.SetError(_package, "Choose a package.")
        If Validator.HasErrors(Body) Then
            Shake()
            Validator.FocusFirstError(Body)
            Return False
        End If

        Dim name = _txtName.Text
        Dim contact = _txtContact.Text
        Dim packageId As Integer? = package.Id
        SetBusy(True, "Saving...")
        Dim result = Await Task.Run(Function() BookingAdmin.CreateWalkIn(name, contact, packageId))
        SetBusy(False)
        Dim fields As New Dictionary(Of String, Control) From {{"name", _txtName}, {"contact", _txtContact}, {"package", _package}}
        If FormErrors.Show(result, fields) Then
            Shake()
            Return False
        End If
        SavedId = CInt(result.Value)
        Return True
    End Function

End Class
