Option Strict On
Option Explicit On
Option Infer On

Imports System.Drawing.Drawing2D
Imports System.Runtime.InteropServices

Namespace UI

    ''' <summary>
    ''' All Win32 declarations of the app: borderless popups (rounded corners, drop shadow, no-activate) and the
    ''' borderless main window (caption drag, edge resize, maximize to the working area).
    ''' </summary>
    Friend NotInheritable Class Native

        Private Sub New()
        End Sub

        Public Const CS_DROPSHADOW As Integer = &H20000       ' class style: soft shadow under the window
        Public Const WS_EX_TOOLWINDOW As Integer = &H80
        Public Const WS_EX_NOACTIVATE As Integer = &H8000000
        Public Const WS_EX_TOPMOST As Integer = &H8

        ' ---------------------------------------------------------------- borderless main window
        Public Const WS_MAXIMIZEBOX As Integer = &H10000      ' Win+Up, drag-to-top snap
        Public Const WS_MINIMIZEBOX As Integer = &H20000      ' taskbar click minimizes / restores
        Public Const WS_SYSMENU As Integer = &H80000          ' system menu (Alt+F4, taskbar menu)

        Public Const WM_GETMINMAXINFO As Integer = &H24       ' asks for the maximized size/position
        Public Const WM_NCHITTEST As Integer = &H84           ' "which part of the window is under the mouse?"
        Public Const WM_NCLBUTTONDOWN As Integer = &HA1       ' mouse down on a non-client part (caption, edge)
        Public Const WM_SYSCOMMAND As Integer = &H112
        Public Const WM_MOUSEMOVE As Integer = &H200
        Public Const WM_LBUTTONDOWN As Integer = &H201

        Public Const SC_MINIMIZE As Integer = &HF020
        Public Const SC_MAXIMIZE As Integer = &HF030
        Public Const SC_RESTORE As Integer = &HF120

        ' WM_NCHITTEST results.
        Public Const HTCLIENT As Integer = 1
        Public Const HTCAPTION As Integer = 2
        Public Const HTLEFT As Integer = 10
        Public Const HTRIGHT As Integer = 11
        Public Const HTTOP As Integer = 12
        Public Const HTTOPLEFT As Integer = 13
        Public Const HTTOPRIGHT As Integer = 14
        Public Const HTBOTTOM As Integer = 15
        Public Const HTBOTTOMLEFT As Integer = 16
        Public Const HTBOTTOMRIGHT As Integer = 17

        Private Const MONITOR_DEFAULTTONEAREST As Integer = 2

        <StructLayout(LayoutKind.Sequential)>
        Public Structure POINTAPI
            Public X As Integer
            Public Y As Integer
        End Structure

        ''' <summary>WM_GETMINMAXINFO payload (lParam points at it).</summary>
        <StructLayout(LayoutKind.Sequential)>
        Public Structure MINMAXINFO
            Public Reserved As POINTAPI
            Public MaxSize As POINTAPI
            Public MaxPosition As POINTAPI
            Public MinTrackSize As POINTAPI
            Public MaxTrackSize As POINTAPI
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure MONITORINFO
            Public Size As Integer
            Public Monitor As RECT
            Public Work As RECT
            Public Flags As Integer
        End Structure

        ''' <summary>Releases the mouse capture so the next WM_NCLBUTTONDOWN starts a system move/resize.</summary>
        <DllImport("user32.dll")>
        Public Shared Function ReleaseCapture() As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll")>
        Public Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll")>
        Private Shared Function MonitorFromWindow(hwnd As IntPtr, flags As Integer) As IntPtr
        End Function

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function GetMonitorInfo(hMonitor As IntPtr, ByRef info As MONITORINFO) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>
        ''' Monitor and working-area rectangles (screen coordinates) of the monitor the window is on.
        ''' Returns False if Windows can't tell (then keep the default maximize).
        ''' </summary>
        Public Shared Function TryGetMonitorAreas(hwnd As IntPtr, ByRef monitor As Rectangle, ByRef work As Rectangle) As Boolean
            Dim hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST)
            If hMon = IntPtr.Zero Then Return False
            Dim info As New MONITORINFO With {.Size = Marshal.SizeOf(GetType(MONITORINFO))}
            If Not GetMonitorInfo(hMon, info) Then Return False
            monitor = Rectangle.FromLTRB(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom)
            work = Rectangle.FromLTRB(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom)
            Return True
        End Function

        ''' <summary>
        ''' Screen point packed in a mouse message's lParam. The words are SIGNED: on a monitor left of / above the
        ''' primary one they are negative, and a plain CShort on the unsigned word would overflow.
        ''' </summary>
        Public Shared Function PointFromLParam(lParam As IntPtr) As Point
            Dim v = lParam.ToInt64()
            Return New Point(SignedWord(CInt(v And &HFFFF)), SignedWord(CInt((v >> 16) And &HFFFF)))
        End Function

        Private Shared Function SignedWord(word As Integer) As Integer
            Return If(word > &H7FFF, word - &H10000, word)
        End Function

        ''' <summary>
        ''' Windows 11 rounded corners for a resizable window (no Region fallback: on Windows 10 it stays square).
        ''' Returns True when Windows accepted the preference.
        ''' </summary>
        Public Shared Function TryRoundWindowCorners(hwnd As IntPtr) As Boolean
            Try
                Dim pref = DWMWCP_ROUND
                Return DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, pref, 4) = 0
            Catch ex As DllNotFoundException
                Return False
            Catch ex As EntryPointNotFoundException
                Return False
            End Try
        End Function

        Private Const DWMWA_WINDOW_CORNER_PREFERENCE As Integer = 33
        Private Const DWMWCP_ROUND As Integer = 2
        Private Const DWMWCP_ROUNDSMALL As Integer = 3

        <DllImport("dwmapi.dll", PreserveSig:=True)>
        Private Shared Function DwmSetWindowAttribute(hwnd As IntPtr, attribute As Integer, ByRef value As Integer, size As Integer) As Integer
        End Function

        Private Const EM_SETCUEBANNER As Integer = &H1501

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As String) As IntPtr
        End Function

        ''' <summary>Grey placeholder text in an empty TextBox; it stays visible while focused until the user types.</summary>
        Public Shared Sub SetCueBanner(box As TextBox, text As String)
            If box.IsHandleCreated Then SendMessage(box.Handle, EM_SETCUEBANNER, New IntPtr(1), If(text, ""))
        End Sub

        Private Const DWMWA_EXTENDED_FRAME_BOUNDS As Integer = 9

        <StructLayout(LayoutKind.Sequential)>
        Private Structure RECT
            Public Left As Integer
            Public Top As Integer
            Public Right As Integer
            Public Bottom As Integer
        End Structure

        <DllImport("dwmapi.dll", PreserveSig:=True)>
        Private Shared Function DwmGetWindowAttribute(hwnd As IntPtr, attribute As Integer, ByRef value As RECT, size As Integer) As Integer
        End Function

        ''' <summary>The window's visible bounds (Form.Bounds includes DWM's invisible resize borders).</summary>
        Public Shared Function VisibleBounds(form As Form) As Rectangle
            Try
                Dim r As RECT
                If DwmGetWindowAttribute(form.Handle, DWMWA_EXTENDED_FRAME_BOUNDS, r, Marshal.SizeOf(GetType(RECT))) = 0 Then
                    Return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
                End If
            Catch ex As DllNotFoundException
            Catch ex As EntryPointNotFoundException
            End Try
            Return form.Bounds
        End Function

        ''' <summary>
        ''' Windows 11 draws smooth (anti-aliased) rounded corners for us. On Windows 10 the call fails and we fall back
        ''' to a Region, which is jagged but still rounded.
        ''' </summary>
        Public Shared Sub RoundCorners(form As Form, radius As Integer, Optional small As Boolean = False)
            Dim ok = False
            Try
                Dim pref = If(small, DWMWCP_ROUNDSMALL, DWMWCP_ROUND)
                ok = DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, pref, 4) = 0 AndAlso
                     Environment.OSVersion.Version.Build >= 22000
            Catch ex As DllNotFoundException
                ok = False
            Catch ex As EntryPointNotFoundException
                ok = False
            End Try
            If ok Then
                form.Region = Nothing
            Else
                Using path = Gfx.RoundedRect(New RectangleF(0, 0, form.Width, form.Height), radius)
                    form.Region = New Region(path)
                End Using
            End If
        End Sub

    End Class

End Namespace
