Option Strict On
Option Explicit On
Option Infer On

Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.Printing
Imports LenSync.UI
Imports LenSync.UI.Controls
Imports LenSync.UI.Dialogs

''' <summary>
''' Large preview of a report before it prints, like the receipt preview: every page exactly as it will print
''' (the wheel reads on from one page to the next; Previous / Next and PageUp / PageDown jump a page; Ctrl+scroll
''' zooms), "Page n of N", and Print report / Close. Printing runs from here through the callback the Create report
''' page passes in (rebuild-and-compare, printer, issue, print); it returns True when the dialog may close.
''' </summary>
Public Class ReportPreviewDialog
    Inherits LsFormDialog

    Private ReadOnly _preview As New PagePreview() With {.WheelTurnsPages = True}
    Private ReadOnly _btnPrev As New LsButton("‹  Previous", ButtonVariant.Ghost)
    Private ReadOnly _btnNext As New LsButton("Next  ›", ButtonVariant.Ghost)
    Private ReadOnly _pageLabel As New Label()
    Private ReadOnly _print As Func(Of ReportPreviewDialog, Task(Of Boolean))

    Public Sub New(printer As ReportPrinter, print As Func(Of ReportPreviewDialog, Task(Of Boolean)))
        MyBase.New("Print preview", printer.Data.Title & " report", SubtitleFor(printer), "Print report", "Close",
                   BodySize.Width, BodySize.Height)
        _print = print

        _pageLabel.Font = Theme.LabelBold
        _pageLabel.ForeColor = Theme.Charcoal
        _pageLabel.BackColor = Theme.White
        _pageLabel.TextAlign = ContentAlignment.MiddleCenter
        _btnPrev.AccessibleName = "Previous page"
        _btnNext.AccessibleName = "Next page"
        _preview.BackColor = Theme.Snow
        Body.Controls.AddRange({_preview, _btnPrev, _pageLabel, _btnNext})
        _preview.TabIndex = 0
        _btnPrev.TabIndex = 1
        _btnNext.TabIndex = 2

        AddHandler _preview.PageChanged, Sub() UpdatePageUi()
        AddHandler _btnPrev.Click, Sub() _preview.PageIndex -= 1
        AddHandler _btnNext.Click, Sub() _preview.PageIndex += 1
        AddHandler Body.Resize, Sub() LayoutBody()
        LayoutBody()
        ShowPrinter(printer)
    End Sub

    ''' <summary>As large as the screen allows (96-dpi units), leaving room for the header and buttons.</summary>
    Private Shared ReadOnly Property BodySize As Size
        Get
            Dim area = Screen.FromPoint(Cursor.Position).WorkingArea
            Dim availW = area.Width / Theme.DpiScale
            Dim availH = area.Height / Theme.DpiScale
            Dim w = CInt(Math.Max(480, Math.Min(960, availW - 160)))
            Dim h = CInt(Math.Max(360, availH - 290))
            Return New Size(w, h)
        End Get
    End Property

    Private Shared Function SubtitleFor(printer As ReportPrinter) As String
        Dim d = printer.Data
        Dim pages = printer.PageCount
        Return $"{ReportService.PeriodText(d.DateFrom, d.DateTo)}  ·  {pages} page{If(pages = 1, "", "s")}  ·  Net sales {Money.Format(d.NetSales)}"
    End Function

    ''' <summary>
    ''' Shows <paramref name="printer"/>'s pages (keeping the page and position). Call it whenever the report was
    ''' rebuilt or issued, before the old printer is used again: the old one may already be disposed.
    ''' </summary>
    Public Sub ShowPrinter(printer As ReportPrinter)
        _preview.SetDocument(printer.PageCount, ReportPrinter.PageHeightPt / ReportPrinter.PageWidthPt,
                             Function(index, widthPx) printer.RenderPreview(index, widthPx), keepPage:=True)
        SetHeader("Print preview", printer.Data.Title & " report", SubtitleFor(printer))
        UpdatePageUi()
    End Sub

    Private Sub UpdatePageUi()
        Dim count = _preview.PageCount
        _btnPrev.Enabled = count > 0 AndAlso _preview.PageIndex > 0
        _btnNext.Enabled = count > 0 AndAlso _preview.PageIndex < count - 1
        _pageLabel.Text = If(count = 0, "", $"Page {_preview.PageIndex + 1} of {count}")
    End Sub

    Private Sub LayoutBody()
        Dim navH = Theme.Dpi(Theme.ButtonHeight)
        Dim navY = Body.Height - navH
        Dim labelW = Theme.Dpi(110)
        Dim cx = Body.Width \ 2
        _pageLabel.Bounds = New Rectangle(cx - labelW \ 2, navY, labelW, navH)
        _btnPrev.Location = New Point(_pageLabel.Left - Theme.Dpi(4) - _btnPrev.Width, navY)
        _btnNext.Location = New Point(_pageLabel.Right + Theme.Dpi(4), navY)
        _preview.Bounds = New Rectangle(0, 0, Body.Width, Math.Max(0, navY - Theme.Dpi(10)))
    End Sub

    Protected Overrides Sub OnOpened()
        MyBase.OnOpened()
        ' Focus the pages so the wheel, arrows and PageUp/PageDown work right away.
        _preview.Focus()
    End Sub

    Protected Overrides Async Function OnSubmitAsync() As Task(Of Boolean)
        SetBusy(True, "Printing...")
        Try
            Return Await _print(Me)
        Finally
            SetBusy(False)
        End Try
    End Function

End Class
