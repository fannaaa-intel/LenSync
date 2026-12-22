Option Strict On
Option Explicit On
Option Infer On

Imports System.Globalization
Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.Models
Imports LenSync.Printing
Imports LenSync.UI
Imports LenSync.UI.Controls
Imports LenSync.UI.Dialogs

Namespace Modules.Reports

    ''' <summary>
    ''' Reports > Create report: the filters (report, period, from, to) in one row at the top, the letter pages exactly
    ''' as they will print filling the space below, and the print bar (summary, page buttons, "Print report") under the
    ''' preview. "Print report" opens the large preview window (ReportPreviewDialog); printing starts there. Every
    ''' print gets a new report no. Right before printing the report is rebuilt; if the sales changed since the
    ''' preview, both previews update and nothing prints.
    ''' </summary>
    Public Class CreateReportPage
        Inherits ModulePage

        Private Shared ReadOnly PH As CultureInfo = CultureInfo.GetCultureInfo("en-PH")
        Private Shared ReadOnly PeriodNames As String() = {"Today", "Yesterday", "This week", "Last 7 days", "This month", "Last month", "This year", "Custom dates"}
        Private Const CustomPeriod As Integer = 7
        Private Const DefaultPeriod As Integer = 4

        Private ReadOnly _type As New LsSelect()
        Private ReadOnly _typeNote As New Label()
        Private ReadOnly _period As New LsSelect()
        Private ReadOnly _from As New LsDatePicker()
        Private ReadOnly _to As New LsDatePicker()
        Private ReadOnly _summary As New Label()
        Private ReadOnly _preview As New PagePreview()
        Private ReadOnly _btnPrev As New LsButton("‹  Previous", ButtonVariant.Ghost)
        Private ReadOnly _btnNext As New LsButton("Next  ›", ButtonVariant.Ghost)
        Private ReadOnly _pageLabel As New Label()
        Private ReadOnly _btnPrint As New LsButton("Print report", ButtonVariant.Primary)
        Private ReadOnly _lblType As Label
        Private ReadOnly _lblPeriod As Label
        Private ReadOnly _lblFrom As Label
        Private ReadOnly _lblTo As Label
        Private ReadOnly _debounce As New Timer() With {.Interval = 220}

        Private _data As ReportData
        Private _printer As ReportPrinter
        Private _seq As Integer
        Private _suppress As Boolean
        Private _loading As Boolean
        Private _printing As Boolean

        Public Sub New()
            MyBase.New("Create report", "Choose a report and period, check the preview, then print it.")
            _lblType = AddFieldLabel("Report")
            _lblPeriod = AddFieldLabel("Period")
            _lblFrom = AddFieldLabel("From")
            _lblTo = AddFieldLabel("To")

            _type.FieldName = "Report"
            _type.Icon = LineIcon.Reports
            _type.SetItems(ReportTypes.All.Select(Function(t) ReportTypes.Title(t)))
            _period.FieldName = "Period"
            _period.Icon = LineIcon.Bookings
            _period.SetItems(PeriodNames)
            For Each picker In {_from, _to}
                picker.DateFormat = "MMM d, yyyy"
                picker.ShowIcon = False
            Next
            _from.FieldName = "From date"
            _to.FieldName = "To date"
            _typeNote.Font = Theme.Label
            _typeNote.ForeColor = Theme.Slate
            _typeNote.BackColor = Theme.White
            _typeNote.AutoEllipsis = True
            _summary.Font = Theme.Label
            _summary.ForeColor = Theme.Charcoal
            _summary.BackColor = Theme.White
            _summary.AutoEllipsis = True
            _summary.TextAlign = ContentAlignment.MiddleLeft
            _pageLabel.Font = Theme.LabelBold
            _pageLabel.ForeColor = Theme.Charcoal
            _pageLabel.BackColor = Theme.White
            _pageLabel.TextAlign = ContentAlignment.MiddleCenter
            _btnPrev.AccessibleName = "Previous page"
            _btnNext.AccessibleName = "Next page"
            _btnPrint.FitToText(130)
            Controls.AddRange({_type, _typeNote, _period, _from, _to, _summary, _preview, _btnPrev, _pageLabel, _btnNext, _btnPrint})

            ' Keyboard order: the filters left to right, then the preview and its page buttons, then Print.
            Dim order As Control() = {_type, _period, _from, _to, _preview, _btnPrev, _btnNext, _btnPrint}
            For i = 0 To order.Length - 1
                order(i).TabIndex = i
            Next

            AddHandler _type.SelectedIndexChanged, Sub()
                                                       _typeNote.Text = ReportTypes.Description(SelectedType)
                                                       If Not _suppress Then ScheduleBuild()
                                                   End Sub
            AddHandler _period.SelectedIndexChanged, Sub() OnPeriodChanged()
            AddHandler _from.ValueChanged, Sub() OnDateEdited()
            AddHandler _to.ValueChanged, Sub() OnDateEdited()
            AddHandler _debounce.Tick, Async Sub()
                                           _debounce.Stop()
                                           Await BuildAsync(keepPage:=False)
                                       End Sub
            AddHandler _preview.PageChanged, Sub() UpdateUi()
            AddHandler _btnPrev.Click, Sub() _preview.PageIndex -= 1
            AddHandler _btnNext.Click, Sub() _preview.PageIndex += 1
            AddHandler _btnPrint.Click, Async Sub() Await PrintAsync()

            _suppress = True
            _type.SelectedIndex = 0
            _period.SelectedIndex = DefaultPeriod
            ApplyPreset(DefaultPeriod)
            _suppress = False
            _preview.ShowMessage("Preparing the preview...")
            UpdateUi()
        End Sub

        Private ReadOnly Property SelectedType As ReportType
            Get
                Return ReportTypes.All(Math.Max(0, _type.SelectedIndex))
            End Get
        End Property

        ''' <summary>Rebuild on every visit: sales may have changed in Add Service since the last one.</summary>
        Protected Overrides ReadOnly Property RefreshOnShow As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides Async Function ReloadAsync() As Task
            _debounce.Stop()
            Await BuildAsync(keepPage:=True)
        End Function

        ''' <summary>Used by History > "Open again": the same report and period (printing gives it a new number).</summary>
        Public Sub Apply(type As ReportType, fromDay As Date, toDay As Date)
            _suppress = True
            Try
                _type.SelectedIndex = Array.IndexOf(ReportTypes.All, type)
                Dim preset = CustomPeriod
                For i = 0 To CustomPeriod - 1
                    Dim r = PresetRange(i, Date.Today)
                    If r.Item1 = fromDay.Date AndAlso r.Item2 = toDay.Date Then
                        preset = i
                        Exit For
                    End If
                Next
                _period.SelectedIndex = preset
                _from.Value = fromDay
                _to.Value = toDay
            Finally
                _suppress = False
            End Try
            Validator.ClearAll(Me)
        End Sub

        ' ---------------------------------------------------------------- period
        ''' <summary>(from, to) for a quick period. Weeks start on Monday.</summary>
        Public Shared Function PresetRange(index As Integer, today As Date) As Tuple(Of Date, Date)
            Dim t = today.Date
            Dim monthStart = New Date(t.Year, t.Month, 1)
            Select Case index
                Case 0 : Return Tuple.Create(t, t)
                Case 1 : Return Tuple.Create(t.AddDays(-1), t.AddDays(-1))
                Case 2 : Return Tuple.Create(t.AddDays(-((CInt(t.DayOfWeek) + 6) Mod 7)), t)
                Case 3 : Return Tuple.Create(t.AddDays(-6), t)
                Case 4 : Return Tuple.Create(monthStart, t)
                Case 5 : Return Tuple.Create(monthStart.AddMonths(-1), monthStart.AddDays(-1))
                Case Else : Return Tuple.Create(New Date(t.Year, 1, 1), t)
            End Select
        End Function

        Private Sub ApplyPreset(index As Integer)
            If index < 0 OrElse index >= CustomPeriod Then Return
            Dim r = PresetRange(index, Date.Today)
            Dim was = _suppress
            _suppress = True
            ' Set in an order that never puts "to" before "from" on the way.
            If r.Item1 > _to.Value Then
                _to.Value = r.Item2
                _from.Value = r.Item1
            Else
                _from.Value = r.Item1
                _to.Value = r.Item2
            End If
            _suppress = was
        End Sub

        Private Sub OnPeriodChanged()
            If _suppress Then Return
            ApplyPreset(_period.SelectedIndex)
            ClearDateErrors()
            ScheduleBuild()
        End Sub

        Private Sub ClearDateErrors()
            Validator.Clear(_from)
            Validator.Clear(_to)
        End Sub

        Private Sub OnDateEdited()
            If _suppress Then Return
            _suppress = True
            _period.SelectedIndex = CustomPeriod
            _suppress = False
            ScheduleBuild()
        End Sub

        Private Sub ScheduleBuild()
            ' Short pause so stepping through dates with Up/Down builds once, not on every day.
            _debounce.Stop()
            _debounce.Start()
            UpdateUi()
        End Sub

        ' ---------------------------------------------------------------- build / preview
        Private Async Function BuildAsync(keepPage As Boolean) As Task
            Dim type = SelectedType
            Dim fromDay = _from.Value
            Dim toDay = _to.Value
            Dim problem = ReportService.RangeProblem(fromDay, toDay)
            If problem IsNot Nothing Then
                _seq += 1
                ' Shown under From: To is the last field in the row, so the message has room to run on under it.
                Validator.SetError(_from, problem)
                ShowNothing("Fix the dates above to see the preview.")
                Return
            End If
            ClearDateErrors()
            _seq += 1
            Dim mine = _seq
            _loading = True
            _preview.Busy = True
            UpdateUi()
            Dim data As ReportData = Nothing
            Dim failure As Exception = Nothing
            Try
                data = Await Task.Run(Function() ReportService.Build(type, fromDay, toDay))
            Catch ex As Exception
                failure = ex
            End Try
            If IsDisposed OrElse mine <> _seq Then Return
            _loading = False
            If failure IsNot Nothing Then
                AppLog.Write(failure, "Building report preview")
                ShowNothing("The preview couldn't be loaded. " & Db.FriendlyMessage(failure))
                Return
            End If
            ShowData(data, keepPage AndAlso _data IsNot Nothing AndAlso _data.Type = type AndAlso _data.DateFrom = fromDay AndAlso _data.DateTo = toDay)
        End Function

        Private Sub ShowData(data As ReportData, keepPage As Boolean)
            Dim printer As New ReportPrinter(data)
            _preview.SetDocument(printer.PageCount, ReportPrinter.PageHeightPt / ReportPrinter.PageWidthPt,
                                 Function(index, widthPx) printer.RenderPreview(index, widthPx), keepPage)
            Dim old = _printer
            _printer = printer
            _data = data
            old?.Dispose()
            _loading = False
            UpdateUi()
        End Sub

        Private Sub ShowNothing(message As String)
            _loading = False
            _preview.ShowMessage(message)
            Dim old = _printer
            _printer = Nothing
            _data = Nothing
            old?.Dispose()
            UpdateUi()
        End Sub

        Private Sub UpdateUi()
            Dim count = _preview.PageCount
            _btnPrev.Enabled = count > 0 AndAlso _preview.PageIndex > 0
            _btnNext.Enabled = count > 0 AndAlso _preview.PageIndex < count - 1
            _pageLabel.Text = If(count = 0, "", $"Page {_preview.PageIndex + 1} of {count}")
            _btnPrint.Enabled = _data IsNot Nothing AndAlso Not _loading AndAlso Not _printing AndAlso Not _debounce.Enabled
            If _data Is Nothing Then
                _summary.Text = ""
            Else
                ' Two short lines: they must fit beside the page buttons even in a small window.
                Dim rows = _data.RowCount
                Dim line2 = If(_data.IsIssued, $"Printed as {_data.ReportNo}",
                               $"{count} page{If(count = 1, "", "s")}  ·  {rows:#,##0} row{If(rows = 1, "", "s")}")
                _summary.Text = $"{_data.MainFigureLabel} {Money.Format(_data.NetSales)}" & vbLf & line2
            End If
        End Sub

        ' ---------------------------------------------------------------- print
        ''' <summary>"Print report": the full preview window; printing runs from its Print button (PrintFromPreviewAsync).</summary>
        Private Async Function PrintAsync() As Task
            If _data Is Nothing OrElse _printer Is Nothing OrElse _printing OrElse _loading Then Return
            _printing = True
            UpdateUi()
            Try
                Await Task.Yield()   ' let the button finish its click before the modal window opens
                If IsDisposed OrElse _printer Is Nothing Then Return
                Using dlg As New ReportPreviewDialog(_printer, AddressOf PrintFromPreviewAsync)
                    dlg.ShowCard(FindForm())
                End Using
            Finally
                _printing = False
                If Not IsDisposed Then UpdateUi()
            End Try
        End Function

        ''' <summary>
        ''' Print button of the preview window. Returns True when the window may close (printed), False to keep it open
        ''' (printer picker cancelled, figures changed and the preview was updated, or an error).
        ''' </summary>
        Private Async Function PrintFromPreviewAsync(dlg As ReportPreviewDialog) As Task(Of Boolean)
            Dim shown = _data
            If shown Is Nothing OrElse IsDisposed Then Return False
            Dim type = shown.Type, fromDay = shown.DateFrom, toDay = shown.DateTo
            ' Rebuild from the records right now: what prints must be what the preview showed.
            Dim fresh = Await RunAsync(Function() ReportService.Build(type, fromDay, toDay), "Preparing report for printing")
            If fresh Is Nothing OrElse IsDisposed Then Return False
            If ReportService.ComputeHash(fresh) <> ReportService.ComputeHash(shown) Then
                ShowData(fresh, keepPage:=True)
                dlg.ShowPrinter(_printer)   ' the old printer was just disposed
                LsDialog.Info("The sales for this period changed after the preview was made (a sale was saved or voided). " &
                              "The preview now shows the latest figures. Check it, then click Print report again.", "Preview updated")
                Return False
            End If

            Dim settings = ReportPrinter.ChoosePrinter(dlg)
            If settings Is Nothing Then Return False
            Dim printerName = settings.PrinterName
            Dim issued = Await RunAsync(Function()
                                            ReportService.Issue(fresh, printerName)
                                            Return True
                                        End Function, "Issuing report")
            If Not issued OrElse IsDisposed Then Return False
            ShowData(fresh, keepPage:=True)
            dlg.ShowPrinter(_printer)   ' now with the report no. in the footer

            Try
                _printer.Print(settings)
            Catch ex As Exception
                AppLog.Write(ex, "Printing report " & fresh.ReportNo)
                LsDialog.Error($"{fresh.ReportNo} was recorded, but the printer reported a problem, so the paper may not have printed. " &
                               "Check that the printer is on and connected, then click Print report again (the new copy gets a new report no.).",
                               "Printing failed")
                Return False
            End Try
            Toast.Show($"{fresh.ReportNo} sent to {printerName}.", ToastKind.Success)
            Return True
        End Function

        ' ---------------------------------------------------------------- layout
        Protected Overrides Sub LayoutContent(area As Rectangle)
            ' Row 1: Report | Period | From | To, side by side. Dates must show the widest date in full (text + padding
            ' + chevron); Period fits "Custom dates" with its icon; Report takes what is left (within limits).
            Dim gap = Theme.Dpi(12)
            Dim fieldH = Theme.Dpi(40)
            Dim lblH = Theme.LabelBold.Height + Theme.Dpi(6)
            Dim dateW = TextRenderer.MeasureText("May 30, 2026", Theme.Body).Width + Theme.Dpi(12 + 36 + 8)
            Dim iconW = Theme.Dpi(28)
            Dim periodW = TextRenderer.MeasureText("Custom dates", Theme.Body).Width + Theme.Dpi(12 + 36 + 8) + iconW
            Dim typeIdeal = ReportTypes.All.Max(Function(t) TextRenderer.MeasureText(ReportTypes.Title(t), Theme.Body).Width) + Theme.Dpi(12 + 36 + 8) + iconW
            Dim spare = area.Width - periodW - dateW * 2 - gap * 3
            ' Small windows: the two drop-downs lose their icons so all four fields stay inside the page.
            Dim compact = spare < typeIdeal
            _type.Icon = If(compact, CType(Nothing, LineIcon?), LineIcon.Reports)
            _period.Icon = If(compact, CType(Nothing, LineIcon?), LineIcon.Bookings)
            If compact Then
                periodW -= iconW
                spare += iconW
            End If
            Dim typeW = Math.Max(Theme.Dpi(120), Math.Min(Theme.Dpi(380), spare))
            Dim x = area.Left
            Dim y = area.Top
            For Each pair In {Tuple.Create(_lblType, CType(_type, Control), typeW), Tuple.Create(_lblPeriod, CType(_period, Control), periodW),
                              Tuple.Create(_lblFrom, CType(_from, Control), dateW), Tuple.Create(_lblTo, CType(_to, Control), dateW)}
                pair.Item1.Bounds = New Rectangle(x, y, pair.Item3, lblH)
                pair.Item2.Bounds = New Rectangle(x, y + lblH, pair.Item3, fieldH)
                x += pair.Item3 + gap
            Next
            ' Under Report/Period: one line describing the report. Under From/To: room for the date message.
            y += lblH + fieldH + Theme.Dpi(4)
            _typeNote.Bounds = New Rectangle(area.Left, y, Math.Max(0, _from.Left - gap - area.Left), Theme.Label.Height + Theme.Dpi(2))
            y += Theme.Dpi(26)

            ' Bottom: the print bar (summary on the left, page buttons and Print report on the right).
            Dim navH = Theme.Dpi(Theme.ButtonHeight)
            Dim barH = Math.Max(navH, Theme.Label.Height * 2 + Theme.Dpi(4))
            Dim barY = area.Bottom - barH
            Dim ny = barY + (barH - navH) \ 2
            _btnPrint.Location = New Point(area.Right - _btnPrint.Width, ny)
            _btnNext.Location = New Point(_btnPrint.Left - Theme.Dpi(20) - _btnNext.Width, ny)
            Dim labelW = Theme.Dpi(100)
            _pageLabel.Bounds = New Rectangle(_btnNext.Left - Theme.Dpi(4) - labelW, ny, labelW, navH)
            _btnPrev.Location = New Point(_pageLabel.Left - Theme.Dpi(4) - _btnPrev.Width, ny)
            _summary.Bounds = New Rectangle(area.Left, barY, Math.Max(0, _btnPrev.Left - Theme.Dpi(16) - area.Left), barH)

            ' The rest goes to the report preview.
            _preview.Bounds = New Rectangle(area.Left, y, area.Width, Math.Max(0, barY - Theme.Dpi(10) - y))
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _debounce.Dispose()
                _printer?.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
