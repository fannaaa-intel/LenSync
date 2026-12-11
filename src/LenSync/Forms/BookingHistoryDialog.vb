Option Strict On
Option Explicit On
Option Infer On

Imports System.Globalization
Imports System.Threading.Tasks
Imports LenSync.Models
Imports LenSync.UI
Imports LenSync.UI.Dialogs

''' <summary>
''' Read-only status history of one booking (Bookings > History or a click on the status pill): received / walk-in ->
''' downpayment -> final payment, or voided / cancelled with the reason. Each step shows its date/time and staff name.
''' </summary>
Public Class BookingHistoryDialog
    Inherits LsFormDialog

    Private Const BodyW As Integer = 460
    Private Const MaxBodyH As Integer = 420

    Public Sub New(booking As Booking, steps As List(Of HistoryStep))
        MyBase.New("Status history", booking.BookingNo, $"{booking.CustomerName} · now {booking.DisplayStatus.ToLowerInvariant()}",
                   "Close", "Cancel", BodyW, BodyHeight96(steps), Theme.TitleLarge)
        SecondaryButton.Visible = False
        Body.AutoScroll = True
        Dim timeline As New Timeline(steps) With {.Location = Point.Empty}
        ' A long history scrolls: leave room for the scroll bar and re-measure at that width.
        Dim w = Theme.Dpi(BodyW) - If(timeline.HeightPx > Theme.Dpi(MaxBodyH), SystemInformation.VerticalScrollBarWidth, 0)
        timeline.Size = New Size(w, Timeline.Measure(steps, w))
        Body.Controls.Add(timeline)
    End Sub

    Private Shared Function BodyHeight96(steps As List(Of HistoryStep)) As Integer
        Dim px = Timeline.Measure(steps, Theme.Dpi(BodyW))
        Return Math.Min(MaxBodyH, CInt(Math.Ceiling(px / Theme.DpiScale)))
    End Function

    Protected Overrides Function OnSubmitAsync() As Task(Of Boolean)
        Return Task.FromResult(True)
    End Function

    ''' <summary>The steps drawn as a vertical rail: a dot per step (the latest one solid), joined by a thin line.</summary>
    Private NotInheritable Class Timeline
        Inherits Control

        Private Shared ReadOnly PH As CultureInfo = CultureInfo.GetCultureInfo("en-PH")
        Private Const Flags As TextFormatFlags = TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.TextBoxControl Or TextFormatFlags.NoPadding
        Private ReadOnly _steps As List(Of HistoryStep)

        Public ReadOnly Property HeightPx As Integer

        Public Sub New(steps As List(Of HistoryStep))
            _steps = steps
            DoubleBuffered = True
            BackColor = Theme.White
            HeightPx = Measure(steps, Theme.Dpi(BodyW))
            AccessibleRole = AccessibleRole.List
            AccessibleName = "Status history"
            AccessibleDescription = String.Join(". ", steps.Select(Function(s) $"{s.Title}, {Meta(s)}, {s.Detail}"))
        End Sub

        Private Shared Function TextLeft() As Integer
            Return Theme.Dpi(30)
        End Function

        Private Shared Function Meta(s As HistoryStep) As String
            Dim at = If(s.At.HasValue, s.At.Value.ToString("MMM d, yyyy · h:mm tt", PH), "Date not recorded")
            Return If(String.IsNullOrEmpty(s.By), at, $"{at} · {s.By}")
        End Function

        ''' <summary>Height of each step in device pixels (title, date · staff, wrapped detail, gap).</summary>
        Private Shared Function StepHeights(steps As List(Of HistoryStep), width As Integer) As List(Of Integer)
            Dim textW = width - TextLeft()
            Return steps.Select(Function(s)
                                    Dim h = TextRenderer.MeasureText(s.Title, Theme.BodyBold, New Size(textW, Integer.MaxValue), Flags).Height
                                    h += Theme.Dpi(2) + TextRenderer.MeasureText(Meta(s), Theme.Label, New Size(textW, Integer.MaxValue), Flags).Height
                                    If Not String.IsNullOrEmpty(s.Detail) Then
                                        h += Theme.Dpi(4) + TextRenderer.MeasureText(s.Detail, Theme.Body, New Size(textW, Integer.MaxValue), Flags).Height
                                    End If
                                    Return h + Theme.Dpi(20)
                                End Function).ToList()
        End Function

        Public Shared Function Measure(steps As List(Of HistoryStep), width As Integer) As Integer
            If steps.Count = 0 Then Return Theme.Dpi(40)
            Return StepHeights(steps, width).Sum() - Theme.Dpi(20)
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            Gfx.HighQuality(g)
            If _steps.Count = 0 Then
                TextRenderer.DrawText(g, "No history recorded for this booking.", Theme.Body, New Point(0, 0), Theme.Slate)
                Return
            End If
            Dim heights = StepHeights(_steps, Width)
            Dim textW = Width - TextLeft()
            Dim dot = Theme.Dpi(12)
            Dim cx = Theme.Dpi(8)
            Dim y = 0
            For i = 0 To _steps.Count - 1
                Dim s = _steps(i)
                Dim titleH = TextRenderer.MeasureText(s.Title, Theme.BodyBold, New Size(textW, Integer.MaxValue), Flags).Height
                Dim dotRect As New Rectangle(cx - dot \ 2, y + (titleH - dot) \ 2, dot, dot)
                ' Rail to the next step.
                If i < _steps.Count - 1 Then
                    Using p As New Pen(Theme.Mist, Math.Max(1, Theme.Dpi(2)))
                        g.DrawLine(p, cx, dotRect.Bottom + Theme.Dpi(3), cx, y + heights(i) + (titleH - dot) \ 2 - Theme.Dpi(3))
                    End Using
                End If
                ' The latest step is solid (where the booking is now); earlier ones are rings.
                If i = _steps.Count - 1 Then
                    Using b As New SolidBrush(Theme.Ink)
                        g.FillEllipse(b, dotRect)
                    End Using
                Else
                    Using p As New Pen(Theme.Charcoal, Math.Max(1, Theme.Dpi(2)))
                        g.DrawEllipse(p, dotRect)
                    End Using
                End If

                Dim ty = y
                TextRenderer.DrawText(g, s.Title, Theme.BodyBold, New Rectangle(TextLeft(), ty, textW, titleH), Theme.Ink, Flags)
                ty += titleH + Theme.Dpi(2)
                Dim metaText = Meta(s)
                Dim metaH = TextRenderer.MeasureText(metaText, Theme.Label, New Size(textW, Integer.MaxValue), Flags).Height
                TextRenderer.DrawText(g, metaText, Theme.Label, New Rectangle(TextLeft(), ty, textW, metaH), Theme.Slate, Flags)
                ty += metaH
                If Not String.IsNullOrEmpty(s.Detail) Then
                    ty += Theme.Dpi(4)
                    Dim detailH = TextRenderer.MeasureText(s.Detail, Theme.Body, New Size(textW, Integer.MaxValue), Flags).Height
                    TextRenderer.DrawText(g, s.Detail, Theme.Body, New Rectangle(TextLeft(), ty, textW, detailH), Theme.Charcoal, Flags)
                End If
                y += heights(i)
            Next
        End Sub

    End Class

End Class
