Option Strict On
Option Explicit On
Option Infer On

Namespace UI.Controls

    Public Enum CaptionButtonKind
        Minimize
        Maximize
        Close
    End Enum

    ''' <summary>
    ''' Minimize, maximize/restore and close for a <see cref="BorderlessWindow"/>, drawn flat with the Windows icon font.
    ''' The maximize glyph follows the window's real state (button, double-click, snap, Win+Up/Down, taskbar).
    ''' Size: 3 x 46 by 34 (96-dpi; 2 buttons when the window can't maximize), placed flush in the top-right corner.
    ''' </summary>
    Public NotInheritable Class WindowButtons
        Inherits Control

        Public Const ButtonWidth As Integer = 46
        Public Const ButtonHeight As Integer = 34

        Private ReadOnly _min As New CaptionButton(CaptionButtonKind.Minimize)
        Private ReadOnly _max As New CaptionButton(CaptionButtonKind.Maximize)
        Private ReadOnly _close As New CaptionButton(CaptionButtonKind.Close)
        Private ReadOnly _tips As New ToolTip()
        Private _window As BorderlessWindow
        Private _showMax As Boolean = True

        Public Sub New()
            SetStyle(ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Theme.White
            TabStop = False
            Size = New Size(Theme.Dpi(ButtonWidth) * 3, Theme.Dpi(ButtonHeight))
            For Each b In {_min, _max, _close}
                Controls.Add(b)
            Next
            AddHandler _min.Click, Sub() If _window IsNot Nothing Then _window.WindowState = FormWindowState.Minimized
            AddHandler _max.Click, Sub() _window?.ToggleMaximize()
            AddHandler _close.Click, Sub() _window?.Close()
            _tips.SetToolTip(_min, "Minimize")
            _tips.SetToolTip(_close, "Close")
            UpdateMaximizeGlyph()
        End Sub

        ''' <summary>True on a navy surface (the sign-in screen): light glyphs and a translucent hover.</summary>
        Public Property OnDark As Boolean
            Get
                Return _close.OnDark
            End Get
            Set(value As Boolean)
                For Each b In {_min, _max, _close}
                    b.OnDark = value
                Next
                BackColor = If(value, Color.Transparent, Theme.White)
            End Set
        End Property

        Public ReadOnly Property MinimizeButton As Control
            Get
                Return _min
            End Get
        End Property

        Public ReadOnly Property MaximizeButton As Control
            Get
                Return _max
            End Get
        End Property

        Public ReadOnly Property CloseButton As Control
            Get
                Return _close
            End Get
        End Property

        Protected Overrides Sub OnParentChanged(e As EventArgs)
            MyBase.OnParentChanged(e)
            Attach(TryCast(FindForm(), BorderlessWindow))
        End Sub

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            Attach(TryCast(FindForm(), BorderlessWindow))
        End Sub

        Private Sub Attach(window As BorderlessWindow)
            If window Is _window Then Return
            If _window IsNot Nothing Then RemoveHandler _window.WindowStateChanged, AddressOf OnWindowStateChanged
            _window = window
            If _window IsNot Nothing Then AddHandler _window.WindowStateChanged, AddressOf OnWindowStateChanged
            UpdateMaximizeGlyph()
        End Sub

        Private Sub OnWindowStateChanged(sender As Object, e As EventArgs)
            ' The mouse is no longer where it was (e.g. minimized from the button), so drop any hover.
            For Each b In {_min, _max, _close}
                b.SetVisualState(False, False)
            Next
            UpdateMaximizeGlyph()
        End Sub

        Private Sub UpdateMaximizeGlyph()
            Dim maximized = _window IsNot Nothing AndAlso _window.WindowState = FormWindowState.Maximized
            _max.Restore = maximized
            ' A fixed window (the log-in) shows only minimize and close.
            ' (Tracked in a field: Control.Visible reads False while the window itself is still hidden.)
            Dim showMax = _window Is Nothing OrElse _window.CanMaximize
            If _showMax <> showMax Then
                _showMax = showMax
                _max.Visible = showMax
                Width = Theme.Dpi(ButtonWidth) * If(showMax, 3, 2)
                PerformLayout()
            End If
            _tips.SetToolTip(_max, _max.AccessibleName)
        End Sub

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            Dim w = Theme.Dpi(ButtonWidth)
            Dim x = Width
            For Each b In {_close, _max, _min}
                If b Is _max AndAlso Not _showMax Then Continue For
                x -= w
                b.Bounds = New Rectangle(x, 0, w, Height)
            Next
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                Attach(Nothing)
                _tips.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

    End Class

    ''' <summary>One flat caption button: light-gray hover (minimize/maximize) or red with a white glyph (close).</summary>
    Public NotInheritable Class CaptionButton
        Inherits Control

        ' Segoe Fluent Icons / Segoe MDL2 Assets code points.
        Private Const GlyphMinimize As Char = ChrW(&HE921)
        Private Const GlyphMaximize As Char = ChrW(&HE922)
        Private Const GlyphRestore As Char = ChrW(&HE923)
        Private Const GlyphClose As Char = ChrW(&HE8BB)

        Private ReadOnly _kind As CaptionButtonKind
        Private _hover As Boolean
        Private _pressed As Boolean
        Private _restore As Boolean

        Public Sub New(kind As CaptionButtonKind)
            _kind = kind
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or
                     ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor, True)
            SetStyle(ControlStyles.Selectable, False)
            TabStop = False
            BackColor = Color.Transparent
            AccessibleRole = AccessibleRole.PushButton
            UpdateName()
        End Sub

        Public ReadOnly Property Kind As CaptionButtonKind
            Get
                Return _kind
            End Get
        End Property

        ''' <summary>Maximize button only: True shows the Restore Down glyph.</summary>
        Public Property Restore As Boolean
            Get
                Return _restore
            End Get
            Set(value As Boolean)
                If _restore = value Then Return
                _restore = value
                UpdateName()
                Invalidate()
            End Set
        End Property

        ''' <summary>Drawn on navy: light glyph, translucent white hover / press.</summary>
        Public Property OnDark As Boolean
            Get
                Return _onDark
            End Get
            Set(value As Boolean)
                _onDark = value
                Invalidate()
            End Set
        End Property
        Private _onDark As Boolean

        ''' <summary>Hover/press state, also settable by the harness for screenshots.</summary>
        Public Sub SetVisualState(hover As Boolean, pressed As Boolean)
            _hover = hover
            _pressed = pressed
            Invalidate()
        End Sub

        Private Sub UpdateName()
            Select Case _kind
                Case CaptionButtonKind.Minimize : AccessibleName = "Minimize"
                Case CaptionButtonKind.Close : AccessibleName = "Close"
                Case Else : AccessibleName = If(_restore, "Restore down", "Maximize")
            End Select
        End Sub

        Private ReadOnly Property Glyph As Char
            Get
                Select Case _kind
                    Case CaptionButtonKind.Minimize : Return GlyphMinimize
                    Case CaptionButtonKind.Close : Return GlyphClose
                    Case Else : Return If(_restore, GlyphRestore, GlyphMaximize)
                End Select
            End Get
        End Property

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            MyBase.OnMouseEnter(e)
            SetVisualState(True, _pressed)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            SetVisualState(False, False)
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button = MouseButtons.Left Then SetVisualState(_hover, True)
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            SetVisualState(ClientRectangle.Contains(e.Location), False)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Dim g = e.Graphics
            Dim fill = Color.Empty
            Dim ink = If(_onDark, Theme.OnInkMuted, Theme.Charcoal)
            If _kind = CaptionButtonKind.Close Then
                If _pressed Then
                    fill = Theme.ClosePressed
                ElseIf _hover Then
                    fill = Theme.CloseHover
                End If
                If Not fill.IsEmpty Then ink = Theme.White
            ElseIf _pressed Then
                fill = If(_onDark, Theme.GlassPressedOnInk, Theme.MistPressed)
            ElseIf _hover Then
                fill = If(_onDark, Theme.GlassHoverOnInk, Theme.SnowHover)
            End If
            If _onDark AndAlso Not fill.IsEmpty Then ink = Theme.White
            If Not fill.IsEmpty Then
                Using b As New SolidBrush(fill)
                    g.FillRectangle(b, ClientRectangle)
                End Using
            End If
            TextRenderer.DrawText(g, Glyph.ToString(), Theme.WindowGlyph, ClientRectangle, ink,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                  TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
        End Sub

    End Class

End Namespace
