Option Strict On
Option Explicit On
Option Infer On

Imports System.Runtime.InteropServices
Imports LenSync.UI.Dialogs

Namespace UI

    ''' <summary>
    ''' Base for LENSYNC's main window(s): no Windows title bar, but every window behaviour users expect from one.
    ''' Taskbar minimize/restore, Win+Up / drag-to-top snap, maximize to the working area of the window's own monitor,
    ''' resize from a 6 px band on every edge and corner (also where child controls cover the edge), Windows 11 rounded
    ''' corners, and "Are you sure you want to exit?" on Close / Alt+F4.
    ''' The subclass draws its own caption area and calls <see cref="CaptionMouseDown"/> from it, and hosts a
    ''' UI.Controls.WindowButtons strip.
    ''' </summary>
    Public Class BorderlessWindow
        Inherits Form
        Implements IMessageFilter

        Private Const ResizeBand As Integer = 6
        Private Const RestoreFraction As Double = 0.85

        Private _lastState As FormWindowState = FormWindowState.Normal
        Private _stateBeforeMinimize As FormWindowState = FormWindowState.Normal
        Private _filterAdded As Boolean
        Private _cursorTarget As Control
        Private _savedCursor As Cursor
        Private _lastCaptionDownUtc As DateTime
        Private _lastCaptionDownPos As Point
        Private _hasCaptionDown As Boolean

        ''' <summary>Raised whenever WindowState really changes (button, double-click, snap, Win+Up/Down, taskbar).</summary>
        Public Event WindowStateChanged As EventHandler

        Public Sub New()
            FormBorderStyle = FormBorderStyle.None
            DoubleBuffered = True
            SetStyle(ControlStyles.ResizeRedraw, True)
        End Sub

        Private _canMaximize As Boolean = True

        ''' <summary>
        ''' False for fixed windows (the log-in): no maximize button, double-click, Win+Up or SC_MAXIMIZE.
        ''' </summary>
        Public Property CanMaximize As Boolean
            Get
                Return _canMaximize
            End Get
            Set(value As Boolean)
                If _canMaximize = value Then Return
                _canMaximize = value
                MaximizeBox = value
                If IsHandleCreated Then UpdateStyles()
                RaiseEvent WindowStateChanged(Me, EventArgs.Empty)
            End Set
        End Property

        ''' <summary>False for fixed-size windows: no resize band on the edges.</summary>
        Public Property CanResize As Boolean = True

        ''' <summary>False for windows that close without "Are you sure you want to exit?" (e.g. the log-in).</summary>
        Public Property ConfirmOnExit As Boolean = True

        ''' <summary>True when Windows accepted the rounded-corner preference (Windows 11).</summary>
        Public ReadOnly Property CornersRounded As Boolean

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim cp = MyBase.CreateParams
                cp.Style = cp.Style Or Native.WS_MINIMIZEBOX Or Native.WS_SYSMENU
                ' Form.CreateParams adds WS_MAXIMIZEBOX itself when MaximizeBox is True, so clear it explicitly.
                cp.Style = If(_canMaximize, cp.Style Or Native.WS_MAXIMIZEBOX, cp.Style And Not Native.WS_MAXIMIZEBOX)
                cp.ClassStyle = cp.ClassStyle Or Native.CS_DROPSHADOW
                Return cp
            End Get
        End Property

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            _CornersRounded = Native.TryRoundWindowCorners(Handle)
            If Not _filterAdded Then
                Application.AddMessageFilter(Me)
                _filterAdded = True
            End If
        End Sub

        Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
            RemoveFilter()
            MyBase.OnHandleDestroyed(e)
        End Sub

        Private Sub RemoveFilter()
            If _filterAdded Then
                Application.RemoveMessageFilter(Me)
                _filterAdded = False
            End If
            RestoreEdgeCursor()
        End Sub

        ' ---------------------------------------------------------------- window state
        Public Sub ToggleMaximize()
            If Not _canMaximize Then Return
            WindowState = If(WindowState = FormWindowState.Maximized, FormWindowState.Normal, FormWindowState.Maximized)
        End Sub

        Protected Overrides Sub OnResize(e As EventArgs)
            MyBase.OnResize(e)
            Dim state = WindowState
            If state = _lastState Then Return
            Dim previous = _lastState
            _lastState = state
            If state = FormWindowState.Minimized Then _stateBeforeMinimize = previous
            If state = FormWindowState.Normal AndAlso previous <> FormWindowState.Normal Then
                ' WinForms re-applies its remembered bounds right after this OnResize, which would undo a resize
                ' made here; so fit the restored window on the next message instead.
                BeginInvoke(New MethodInvoker(AddressOf FitRestoredBounds))
            End If
            RaiseEvent WindowStateChanged(Me, EventArgs.Empty)
        End Sub

        ''' <summary>A restored window that doesn't fit the working area becomes 85% of it, centered.</summary>
        Private Sub FitRestoredBounds()
            If IsDisposed OrElse WindowState <> FormWindowState.Normal Then Return
            Dim wa = Screen.FromHandle(Handle).WorkingArea
            If Width > wa.Width OrElse Height > wa.Height Then
                Dim w = Math.Max(MinimumSize.Width, CInt(wa.Width * RestoreFraction))
                Dim h = Math.Max(MinimumSize.Height, CInt(wa.Height * RestoreFraction))
                Bounds = New Rectangle(wa.Left + (wa.Width - w) \ 2, wa.Top + (wa.Height - h) \ 2, w, h)
            ElseIf Not wa.Contains(Bounds) Then
                Location = New Point(Math.Max(wa.Left, Math.Min(Left, wa.Right - Width)),
                                     Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height)))
            End If
        End Sub

        ' ---------------------------------------------------------------- caption drag
        ''' <summary>
        ''' Call from the MouseDown of an empty caption area: drag moves the window (with Aero Snap), a double-click
        ''' toggles maximize. The double-click is detected here because the system move loop swallows the first click.
        ''' </summary>
        Public Sub CaptionMouseDown(e As MouseEventArgs)
            If e.Button <> MouseButtons.Left Then Return
            Dim pos = System.Windows.Forms.Cursor.Position
            Dim nowUtc = DateTime.UtcNow
            Dim dbl = SystemInformation.DoubleClickSize
            Dim isDouble = e.Clicks >= 2 OrElse
                (_hasCaptionDown AndAlso
                 (nowUtc - _lastCaptionDownUtc).TotalMilliseconds <= SystemInformation.DoubleClickTime AndAlso
                 Math.Abs(pos.X - _lastCaptionDownPos.X) <= dbl.Width AndAlso
                 Math.Abs(pos.Y - _lastCaptionDownPos.Y) <= dbl.Height)
            If isDouble AndAlso _canMaximize Then
                _hasCaptionDown = False
                ToggleMaximize()
                Return
            End If
            _hasCaptionDown = True
            _lastCaptionDownUtc = nowUtc
            _lastCaptionDownPos = pos
            Native.ReleaseCapture()
            Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, New IntPtr(Native.HTCAPTION), IntPtr.Zero)
        End Sub

        ' ---------------------------------------------------------------- resize band
        ''' <summary>Hit-test code for a client point: an edge/corner code inside the resize band, else HTCLIENT.</summary>
        Public Function HitTestEdge(clientPoint As Point) As Integer
            If WindowState <> FormWindowState.Normal OrElse Not CanResize Then Return Native.HTCLIENT
            Dim band = Theme.Dpi(ResizeBand)
            Dim left = clientPoint.X < band
            Dim right = clientPoint.X >= ClientSize.Width - band
            Dim top = clientPoint.Y < band
            Dim bottom = clientPoint.Y >= ClientSize.Height - band
            If top AndAlso left Then Return Native.HTTOPLEFT
            If top AndAlso right Then Return Native.HTTOPRIGHT
            If bottom AndAlso left Then Return Native.HTBOTTOMLEFT
            If bottom AndAlso right Then Return Native.HTBOTTOMRIGHT
            If left Then Return Native.HTLEFT
            If right Then Return Native.HTRIGHT
            If top Then Return Native.HTTOP
            If bottom Then Return Native.HTBOTTOM
            Return Native.HTCLIENT
        End Function

        Private Shared Function CursorFor(hit As Integer) As Cursor
            Select Case hit
                Case Native.HTLEFT, Native.HTRIGHT : Return Cursors.SizeWE
                Case Native.HTTOP, Native.HTBOTTOM : Return Cursors.SizeNS
                Case Native.HTTOPLEFT, Native.HTBOTTOMRIGHT : Return Cursors.SizeNWSE
                Case Native.HTTOPRIGHT, Native.HTBOTTOMLEFT : Return Cursors.SizeNESW
                Case Else : Return Nothing
            End Select
        End Function

        Protected Overrides Sub WndProc(ByRef m As Message)
            Select Case m.Msg
                Case Native.WM_NCHITTEST
                    ' The form's own surface (where no child control covers it).
                    MyBase.WndProc(m)
                    If m.Result.ToInt64() = Native.HTCLIENT Then
                        Dim hit = HitTestEdge(PointToClient(Native.PointFromLParam(m.LParam)))
                        If hit <> Native.HTCLIENT Then m.Result = New IntPtr(hit)
                    End If
                    Return
                Case Native.WM_SYSCOMMAND
                    ' A fixed window ignores maximize requests (taskbar menu, scripts).
                    If Not _canMaximize AndAlso (m.WParam.ToInt64() And &HFFF0) = Native.SC_MAXIMIZE Then Return
                Case Native.WM_GETMINMAXINFO
                    MyBase.WndProc(m)
                    ApplyWorkingAreaMaximize(m.LParam)
                    Return
            End Select
            MyBase.WndProc(m)
        End Sub

        ''' <summary>
        ''' A borderless window would maximize over the taskbar. Maximize to the working area of the monitor the window
        ''' is on: position relative to that monitor's top-left, size = the working area.
        ''' </summary>
        Private Sub ApplyWorkingAreaMaximize(lParam As IntPtr)
            Dim monitor, work As Rectangle
            If Not Native.TryGetMonitorAreas(Handle, monitor, work) Then Return
            Dim info = CType(Marshal.PtrToStructure(lParam, GetType(Native.MINMAXINFO)), Native.MINMAXINFO)
            info.MaxPosition.X = work.Left - monitor.Left
            info.MaxPosition.Y = work.Top - monitor.Top
            info.MaxSize.X = work.Width
            info.MaxSize.Y = work.Height
            Marshal.StructureToPtr(info, lParam, False)
        End Sub

        ''' <summary>
        ''' Child controls cover the window's edges, so their mouse messages never reach WM_NCHITTEST of the form.
        ''' Inside the resize band show the resize cursor and turn a left press into a system resize.
        ''' </summary>
        Private Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
            If m.Msg <> Native.WM_MOUSEMOVE AndAlso m.Msg <> Native.WM_LBUTTONDOWN Then Return False
            If m.HWnd = Handle OrElse Not IsHandleCreated OrElse Not Enabled Then Return False
            Dim ctl = Control.FromChildHandle(m.HWnd)
            If ctl Is Nothing OrElse ctl.FindForm() IsNot Me Then Return False

            Dim hit = HitTestEdge(PointToClient(System.Windows.Forms.Cursor.Position))
            If hit = Native.HTCLIENT Then
                RestoreEdgeCursor()
                Return False
            End If
            Dim edgeCursor = CursorFor(hit)
            If m.Msg = Native.WM_MOUSEMOVE Then
                SetEdgeCursor(ctl, edgeCursor)
                Return False
            End If
            RestoreEdgeCursor()
            Native.ReleaseCapture()
            Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, New IntPtr(hit), IntPtr.Zero)
            Return True
        End Function

        ''' <summary>
        ''' Sets the cursor through the control's own Cursor property (not just Cursor.Current) so its WM_SETCURSOR
        ''' doesn't flick it back to an arrow on the next move; restored when the mouse leaves the band.
        ''' </summary>
        Private Sub SetEdgeCursor(ctl As Control, edgeCursor As Cursor)
            If _cursorTarget IsNot ctl Then
                RestoreEdgeCursor()
                _cursorTarget = ctl
                _savedCursor = ctl.Cursor
            End If
            If ctl.Cursor IsNot edgeCursor Then ctl.Cursor = edgeCursor
            System.Windows.Forms.Cursor.Current = edgeCursor
        End Sub

        Private Sub RestoreEdgeCursor()
            If _cursorTarget Is Nothing Then Return
            If Not _cursorTarget.IsDisposed Then _cursorTarget.Cursor = _savedCursor
            _cursorTarget = Nothing
            _savedCursor = Nothing
        End Sub

        ' ---------------------------------------------------------------- close
        ''' <summary>
        ''' True when this close is a log-out (the app goes back to the log-in screen), so no exit question is asked.
        ''' Default: a log-in form is visible.
        ''' </summary>
        Protected Overridable Function IsLogoutClose() As Boolean
            For Each f As Form In Application.OpenForms
                If f IsNot Me AndAlso f.Visible AndAlso f.GetType().Name.IndexOf("Login", StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
            Next
            Return False
        End Function

        ''' <summary>
        ''' Asks BEFORE MyBase.OnFormClosing, so "No" also leaves the FormClosing handlers of the subclass unrun.
        ''' </summary>
        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            If Not e.Cancel AndAlso e.CloseReason = CloseReason.UserClosing AndAlso ConfirmOnExit AndAlso Not IsLogoutClose() Then
                ' A minimized owner would hide the question (owned windows hide with it).
                If WindowState = FormWindowState.Minimized Then WindowState = _stateBeforeMinimize
                If Not LsDialog.Confirm("Are you sure you want to exit?", "Exit LENSYNC?", "Exit", "Cancel") Then
                    e.Cancel = True
                    Return
                End If
            End If
            MyBase.OnFormClosing(e)
        End Sub

        Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
            RemoveFilter()
            MyBase.OnFormClosed(e)
        End Sub

    End Class

End Namespace
