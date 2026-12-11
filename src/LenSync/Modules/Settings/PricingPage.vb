Option Strict On
Option Explicit On
Option Infer On

Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.Models
Imports LenSync.UI
Imports LenSync.UI.Controls
Imports LenSync.UI.Dialogs

Namespace Modules.Settings

    ''' <summary>Settings > Packages. (Add-ons were removed in Dec 2026: extras are billed as Other items.)</summary>
    Public Class PricingPage
        Inherits ModulePage

        Private ReadOnly _search As New LsTextBox()
        Private ReadOnly _showInactive As New LsCheck("Show inactive")
        Private ReadOnly _grid As New LsGrid()
        Private ReadOnly _btnNew As New LsButton("New package", ButtonVariant.Primary)
        Private ReadOnly _btnEdit As New LsButton("Edit", ButtonVariant.Secondary)
        Private ReadOnly _btnActive As New LsButton("Deactivate", ButtonVariant.Secondary)
        Private _items As New List(Of PriceItem)

        Public Sub New()
            MyBase.New("Packages", "Packages customers can book. Price changes apply to new bills; past receipts keep their price.")
            AddAction(_btnNew)
            _search.Placeholder = "Search packages"
            _search.FieldName = _search.Placeholder
            _showInactive.Width = _showInactive.PreferredWidth()
            _grid.EmptyText = "No packages to show."
            _grid.AddTextColumn("name", "Name", 26)
            _grid.AddTextColumn("inclusions", "Inclusions", 46)
            _grid.AddTextColumn("price", "Price", 14, alignRight:=True)
            _grid.AddStatusColumn("status", "Status", 12)
            Controls.AddRange({_search, _showInactive, _btnEdit, _btnActive, _grid})

            AddHandler _search.TextChanged, Sub() Fill()
            AddHandler _showInactive.CheckedChanged, Sub() Fill()
            AddHandler _grid.SelectionChanged, Sub() UpdateButtons()
            AddHandler _grid.CellDoubleClick, Sub(s, e) If e.RowIndex >= 0 Then EditSelected()
            AddHandler _grid.KeyDown, Sub(s, e)
                                          If e.KeyCode = Keys.Enter Then
                                              e.Handled = True
                                              EditSelected()
                                          End If
                                      End Sub
            AddHandler _btnNew.Click, Sub() CreateItem()
            AddHandler _btnEdit.Click, Sub() EditSelected()
            AddHandler _btnActive.Click, Sub() ToggleSelected()
            UpdateButtons()
        End Sub

        Public Overrides Async Function ReloadAsync() As Task
            Dim data = Await RunAsync(Function() PricingAdmin.List(), "Loading packages")
            If data Is Nothing Then Return
            _items = data
            Fill()
        End Function

        Private Sub Fill(Optional selectId As Integer = 0)
            Dim keepId = If(selectId <> 0, selectId, If(TryCast(_grid.SelectedItem, PriceItem)?.Id, 0))
            Dim q = _search.Text.Trim()
            _grid.Rows.Clear()
            For Each item In _items
                If Not item.IsActive AndAlso Not _showInactive.Checked AndAlso item.Id <> selectId Then Continue For
                If q.Length > 0 AndAlso item.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 AndAlso
                   item.Inclusions.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 Then Continue For
                Dim status = If(item.IsActive, "Active", "Inactive")
                Dim index = _grid.Rows.Add(item.Name, item.Inclusions.Replace(vbCrLf, " · ").Replace(vbLf, " · "), Money.Format(item.Price), status)
                _grid.Rows(index).Cells("inclusions").ToolTipText = item.Inclusions
                _grid.Rows(index).Tag = item
            Next
            If keepId <> 0 Then _grid.SelectWhere(Function(t) DirectCast(t, PriceItem).Id = keepId)
            UpdateButtons()
        End Sub

        Private ReadOnly Property Selected As PriceItem
            Get
                Return TryCast(_grid.SelectedItem, PriceItem)
            End Get
        End Property

        Private Sub UpdateButtons()
            Dim item = Selected
            _btnEdit.Enabled = item IsNot Nothing
            _btnActive.Enabled = item IsNot Nothing
            _btnActive.Text = If(item IsNot Nothing AndAlso Not item.IsActive, "Reactivate", "Deactivate")
            _btnActive.FitToText()
            PerformLayout()
        End Sub

        Protected Overrides Sub LayoutContent(area As Rectangle)
            Dim gap = Theme.Dpi(10)
            Dim y = area.Top
            Dim right = area.Right
            For Each b In {_btnActive, _btnEdit}
                b.Location = New Point(right - b.Width, y + 1)
                right = b.Left - gap
            Next
            Dim searchW = Math.Max(Theme.Dpi(160), Math.Min(Theme.Dpi(320), right - area.Left - _showInactive.Width - Theme.Dpi(40)))
            _search.Bounds = New Rectangle(area.Left, y, searchW, Theme.Dpi(40))
            _showInactive.Location = New Point(_search.Right + Theme.Dpi(20), y + (Theme.Dpi(40) - _showInactive.Height) \ 2)
            Dim gridTop = _search.Bottom + Theme.Dpi(16)
            _grid.Bounds = New Rectangle(area.Left, gridTop, area.Width, Math.Max(0, area.Bottom - gridTop))
        End Sub

        ' ---------------------------------------------------------------- actions
        Private Async Sub CreateItem()
            Dim newId As Integer
            Using dlg As New PriceItemDialog()
                If dlg.ShowCard() <> DialogResult.OK Then Return
                newId = dlg.SavedId
            End Using
            Await ReloadAsync()
            Fill(newId)
            Toast.Show("Package added.", ToastKind.Success)
        End Sub

        Private Async Sub EditSelected()
            Dim item = Selected
            If item Is Nothing Then Return
            Using dlg As New PriceItemDialog(item)
                If dlg.ShowCard() <> DialogResult.OK Then Return
            End Using
            Await ReloadAsync()
            Fill(item.Id)
            Toast.Show("Package saved.", ToastKind.Success)
        End Sub

        Private Async Sub ToggleSelected()
            Dim item = Selected
            If item Is Nothing Then Return
            Dim activate = Not item.IsActive
            If Not activate AndAlso Not LsDialog.ConfirmDiscard(
                $"'{item.Name}' will no longer be offered for new bookings and bills. Past receipts are not changed.",
                "Deactivate this package?", "Keep active", "Deactivate") Then Return
            Dim id = item.Id
            Dim result = Await RunAsync(Function() PricingAdmin.SetActive(id, activate), "Changing status")
            If result Is Nothing OrElse FormErrors.Show(result, Nothing) Then Return
            Await ReloadAsync()
            Fill(id)
            Toast.Show(If(activate, $"'{item.Name}' is available again.", $"'{item.Name}' was deactivated."), ToastKind.Success)
        End Sub

    End Class

End Namespace
