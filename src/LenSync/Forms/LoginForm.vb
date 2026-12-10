Option Strict On
Option Explicit On
Option Infer On

Imports System.Drawing.Drawing2D
Imports System.Globalization
Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.UI
Imports LenSync.UI.Controls
Imports LenSync.UI.Dialogs

''' <summary>
''' Sign-in screen (full window), split in two:
''' - left: the brand panel (ink gradient with soft light, lens rings and a dot grid; the LENSYNC logo and date,
'''   a headline, what the system does, and the studio's logo / name / address in a frosted card);
''' - right: a clean white pane with the sign-in form (Username, Password with show/hide, Forgot password, Log in).
''' Closes with DialogResult.OK once a user is signed in (and has replaced a temporary password).
''' </summary>
Public Class LoginForm
    Inherits BorderlessWindow

    Private ReadOnly _windowButtons As New WindowButtons()
    Private ReadOnly _brand As New BrandPanel()
    Private ReadOnly _pane As New Panel()
    Private ReadOnly _form As New Panel()
    Private ReadOnly _lblUser As New Label()
    Private ReadOnly _lblPass As New Label()
    Private ReadOnly _capsHint As New Label()
    Private ReadOnly _txtUser As New LsTextBox()
    Private ReadOnly _txtPass As New LsTextBox()
    Private ReadOnly _lnkForgot As New LinkLabel()
    Private ReadOnly _notice As New InlineNotice()
    Private ReadOnly _btnLogIn As New LsButton(LogInText, ButtonVariant.Primary)
    Private ReadOnly _lblNoAccount As New Label()
    Private ReadOnly _footer As New Label()
    Private ReadOnly _lockTimer As New Timer() With {.Interval = 500}
    Private ReadOnly _shakeTween As New Tween()
    Private ReadOnly _noticeTween As New Tween()
    Private _noticeSlot As Double

    Private _subtitleTop As Integer
    Private _subtitleH As Integer
    Private _dividerTop As Integer
    Private _lockedUser As String
    Private _lockedUntil As DateTime
    Private _busy As Boolean

    Private Const FormWidth As Integer = 380
    Private Const Heading As String = "Welcome back"
    Private Const Subtitle As String = "Log in to your LENSYNC account to continue."
    Private Shared ReadOnly LogInText As String = "Log in   " & ChrW(&H2192)

    Public Sub New()
        AutoScaleMode = AutoScaleMode.None
        Text = "LENSYNC - Log in"
        Brand.ApplyIcon(Me)
        BackColor = Theme.White
        Font = Theme.Body
        StartPosition = FormStartPosition.CenterScreen
        Dim wa = Screen.PrimaryScreen.WorkingArea
        Size = New Size(Math.Min(Theme.Dpi(1100), wa.Width), Math.Min(Theme.Dpi(700), wa.Height))
        ' Borderless, fixed size (no maximize / resize), only minimize + close; closing it needs no exit question.
        CanMaximize = False
        CanResize = False
        ConfirmOnExit = False
        KeyPreview = True
        DoubleBuffered = True
        BuildLayout()
    End Sub

    Private Sub BuildLayout()
        _pane.BackColor = Theme.White
        _pane.AutoScroll = True
        _form.BackColor = Theme.White
        AddHandler _form.Paint, AddressOf PaintFormHeader
        Controls.Add(_pane)
        Controls.Add(_brand)
        Controls.Add(_windowButtons)
        _windowButtons.BringToFront()
        _pane.Controls.Add(_form)
        ' Empty space on either side drags the window (it has no title bar).
        For Each surface In New Control() {_brand, _pane, _form}
            AddHandler surface.MouseDown, Sub(s, e) CaptionMouseDown(e)
        Next

        StyleLabel(_lblUser, "Username")
        StyleLabel(_lblPass, "Password")
        _capsHint.Text = "Caps Lock is on"
        _capsHint.Font = Theme.LabelBold
        _capsHint.ForeColor = Theme.Ink
        _capsHint.TextAlign = ContentAlignment.BottomRight
        _capsHint.Visible = False

        For Each txt In {_txtUser, _txtPass}
            txt.Soft = True
        Next
        _txtUser.FieldName = "Username"
        _txtPass.FieldName = "Password"
        _txtUser.Icon = LineIcon.User
        _txtUser.Placeholder = "Enter your username"
        _txtUser.MaxLength = 50
        _txtPass.Icon = LineIcon.Lock
        _txtPass.Placeholder = "Enter your password"
        _txtPass.IsPassword = True
        _txtPass.MaxLength = Passwords.MaxLength

        _lnkForgot.Text = "Forgot password?"
        _lnkForgot.Font = Theme.LabelBold
        _lnkForgot.AutoSize = True
        _lnkForgot.LinkColor = Theme.Ink
        _lnkForgot.ActiveLinkColor = Theme.Charcoal
        _lnkForgot.VisitedLinkColor = Theme.Ink
        _lnkForgot.DisabledLinkColor = Theme.Silver
        _lnkForgot.LinkBehavior = LinkBehavior.HoverUnderline

        _btnLogIn.Height = Theme.Dpi(48)
        AcceptButton = _btnLogIn

        ' LENSYNC has no self sign-up: the administrator creates accounts in Settings.
        _lblNoAccount.Text = "No account yet? Ask your studio administrator."
        _lblNoAccount.Font = Theme.Hint
        _lblNoAccount.ForeColor = Theme.Slate
        _lblNoAccount.TextAlign = ContentAlignment.MiddleCenter

        _footer.Text = "LENSYNC  ·  Billing and Payment System  ·  Cagayan State University - Aparri"
        _footer.Font = Theme.Hint
        _footer.ForeColor = Theme.Silver
        _footer.TextAlign = ContentAlignment.MiddleCenter
        _footer.AutoEllipsis = True
        _pane.Controls.Add(_footer)

        _form.Controls.AddRange({_lblUser, _capsHint, _txtUser, _lblPass, _txtPass, _lnkForgot, _notice, _btnLogIn, _lblNoAccount})
        _txtUser.TabIndex = 0
        _txtPass.TabIndex = 1
        _btnLogIn.TabIndex = 2
        _lnkForgot.TabIndex = 3

        AddHandler _btnLogIn.Click, AddressOf OnSignInClick
        AddHandler _lnkForgot.LinkClicked, AddressOf OnForgotClick
        AddHandler _txtPass.KeyUp, Sub() UpdateCapsHint()
        AddHandler _txtPass.InnerTextBox.Enter, Sub() UpdateCapsHint()
        AddHandler _txtPass.InnerTextBox.Leave, Sub() _capsHint.Visible = False
        AddHandler _txtUser.TextChanged, AddressOf OnCredentialsEdited
        AddHandler _txtPass.TextChanged, AddressOf OnCredentialsEdited
        AddHandler _lockTimer.Tick, Sub() RefreshLockNotice(False)
        AddHandler _notice.VisibleChanged, Sub() AnimateNoticeSlot()
    End Sub

    Private Shared Sub StyleLabel(lbl As Label, text As String)
        lbl.Text = text
        lbl.Font = Theme.LabelBold
        lbl.ForeColor = Theme.Charcoal
        lbl.AutoSize = False
        lbl.TextAlign = ContentAlignment.BottomLeft
    End Sub

    ' ---------------------------------------------------------------- layout
    Protected Overrides Sub OnLayout(e As LayoutEventArgs)
        MyBase.OnLayout(e)
        If _brand Is Nothing Then Return
        Dim w = ClientSize.Width
        Dim h = ClientSize.Height
        ' Brand panel takes 46% of the width (at least 340 px); the form gets the rest.
        Dim brandW = Math.Max(Theme.Dpi(340), CInt(w * 0.46))
        _brand.Bounds = New Rectangle(0, 0, brandW, h)
        _pane.Bounds = New Rectangle(brandW, 0, Math.Max(0, w - brandW), h)
        _windowButtons.Location = New Point(w - _windowButtons.Width, 0)
        LayoutPane()
    End Sub

    ''' <summary>Positions the form block's controls, then centers the block in the right-hand pane.</summary>
    Private Sub LayoutPane()
        Dim fw = Math.Min(Theme.Dpi(FormWidth), Math.Max(Theme.Dpi(260), _pane.ClientSize.Width - Theme.Dpi(56)))

        ' Header (painted): heading and subtitle.
        _subtitleTop = Theme.TitleLarge.Height + Theme.Dpi(4)
        _subtitleH = TextRenderer.MeasureText(Subtitle, Theme.Body, New Size(fw, 0),
                                              TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding).Height
        Dim y = _subtitleTop + _subtitleH + Theme.Dpi(30)

        Dim labelH = Theme.LabelBold.Height + Theme.Dpi(4)
        Dim fieldH = Theme.Dpi(46)
        Dim errorRoom = Theme.Dpi(28)   ' Validator draws its message line here
        _lblUser.Bounds = New Rectangle(0, y, fw, labelH)
        _txtUser.Bounds = New Rectangle(0, _lblUser.Bottom + Theme.Dpi(6), fw, fieldH)
        y = _txtUser.Bottom + errorRoom
        _lblPass.Bounds = New Rectangle(0, y, fw \ 2, labelH)
        _capsHint.Bounds = New Rectangle(fw \ 2, y, fw - fw \ 2, labelH)
        _txtPass.Bounds = New Rectangle(0, _lblPass.Bottom + Theme.Dpi(6), fw, fieldH)
        ' "Forgot password?" sits on the right of the password's message line (that message is short, on the left).
        _lnkForgot.Location = New Point(fw - _lnkForgot.Width, _txtPass.Bottom + Theme.Dpi(6))
        y = Math.Max(_txtPass.Bottom + errorRoom, _lnkForgot.Bottom) + Theme.Dpi(14)

        ' The notice opens a slot only while it is shown; the button glides down/up as the slot grows/shrinks.
        Dim noticeH = Theme.Dpi(50)
        Dim slot = CInt((noticeH + Theme.Dpi(14)) * Easing.OutCubic(_noticeSlot))
        _notice.Bounds = New Rectangle(0, y, fw, Math.Max(1, Math.Min(noticeH, slot)))
        y += slot
        _btnLogIn.Bounds = New Rectangle(0, y, fw, _btnLogIn.Height)
        y = _btnLogIn.Bottom + Theme.Dpi(26)
        _dividerTop = y   ' painted
        y += Theme.Dpi(18)
        Dim hintH = Theme.Hint.Height + Theme.Dpi(4)
        _lblNoAccount.Bounds = New Rectangle(0, y, fw, hintH)
        y = _lblNoAccount.Bottom

        ' Center on the height WITHOUT the notice, so the fields never jump when a message appears.
        Dim restingH = y - slot
        Dim footerH = Theme.Hint.Height + Theme.Dpi(8)
        Dim margin = Theme.Dpi(24)
        Dim usableH = _pane.ClientSize.Height - footerH - margin
        Dim top = Math.Max(margin, (usableH - restingH) \ 2)
        Dim left = If(_shakeTween.IsRunning, _form.Left, Math.Max(margin, (_pane.ClientSize.Width - fw) \ 2))
        _form.Bounds = New Rectangle(left, top, fw, y)
        _footer.Bounds = New Rectangle(Theme.Dpi(16), Math.Max(_form.Bottom + margin, _pane.ClientSize.Height - footerH - Theme.Dpi(14)),
                                       Math.Max(0, _pane.ClientSize.Width - Theme.Dpi(32)), footerH)
        _form.Invalidate()
    End Sub

    Private Sub AnimateNoticeSlot()
        Dim target = If(_notice.Visible, 1.0, 0.0)
        Dim from = _noticeSlot
        If from = target Then Return
        _noticeTween.Start(Theme.OpenMs,
            Sub(t)
                _noticeSlot = from + (target - from) * t
                PerformLayout()
            End Sub)
    End Sub

    Private Sub PaintFormHeader(sender As Object, e As PaintEventArgs)
        Dim g = e.Graphics
        Gfx.HighQuality(g)
        TextRenderer.DrawText(g, Heading, Theme.TitleLarge, New Point(-Theme.Dpi(1), 0), Theme.Ink, TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
        TextRenderer.DrawText(g, Subtitle, Theme.Body, New Rectangle(0, _subtitleTop, _form.Width, _subtitleH + Theme.Dpi(4)),
                              Theme.Slate, TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
        Using p As New Pen(Theme.Mist, Math.Max(1.0F, Theme.Dpi(1.0F)))
            g.DrawLine(p, 0, _dividerTop, _form.Width, _dividerTop)
        End Using
    End Sub

    ' ---------------------------------------------------------------- startup
    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _brand.Animate()
        _txtUser.Focus()
        ' Studio name / address / logo for the brand panel, and an early warning if the database is down.
        Dim message As String = Nothing
        Dim studio As String = Nothing
        Dim address As String = Nothing
        Dim logo As Image = Nothing
        Dim ok = Await Task.Run(
            Function()
                If Not Db.TestConnection(message) Then Return False
                Try
                    studio = AppSettings.GetValue(AppSettings.BusinessName)
                    address = AppSettings.GetValue(AppSettings.Address)
                    Dim logoPath = AppSettings.GetValue(AppSettings.LogoPath)
                    If Not String.IsNullOrEmpty(logoPath) AndAlso IO.File.Exists(logoPath) Then logo = StudioAdmin.LoadImageCopy(logoPath)
                Catch ex As Exception
                    AppLog.Write(ex, "Loading studio details for the log-in screen")
                End Try
                Return True
            End Function)
        If IsDisposed Then
            logo?.Dispose()
            Return
        End If
        If ok Then
            _brand.SetStudio(studio, address, logo)
        Else
            _notice.ShowMessage(message, NoticeKind.Error)
        End If
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        ' Enter in the username box moves to the password (instead of trying to sign in with no password).
        If keyData = Keys.Enter AndAlso _txtUser.InnerTextBox.Focused AndAlso _txtPass.Text.Length = 0 AndAlso _txtUser.Text.Trim().Length > 0 Then
            _txtPass.Focus()
            Return True
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Protected Overrides Sub OnActivated(e As EventArgs)
        MyBase.OnActivated(e)
        UpdateCapsHint()
    End Sub

    Private Sub UpdateCapsHint()
        _capsHint.Visible = _txtPass.InnerTextBox.Focused AndAlso IsKeyLocked(Keys.CapsLock)
    End Sub

    ''' <summary>Clears the password field without counting it as the user "correcting" (keeps the notice).</summary>
    Private Sub ClearPassword()
        _clearingByCode = True
        _txtPass.Text = ""
        _clearingByCode = False
    End Sub
    Private _clearingByCode As Boolean

    Private Sub OnCredentialsEdited(sender As Object, e As EventArgs)
        ' A stale "invalid" message goes away once the user starts correcting; lock/DB notices stay.
        If _clearingByCode Then Return
        If _notice.Visible AndAlso _notice.Kind = NoticeKind.Error AndAlso Not IsLockedFor(_txtUser.Text.Trim()) AndAlso Not _busy Then
            If _notice.Text.StartsWith(Auth.GenericInvalid, StringComparison.Ordinal) Then _notice.HideMessage()
        End If
    End Sub

    ' ---------------------------------------------------------------- sign in
    Private Async Sub OnSignInClick(sender As Object, e As EventArgs)
        If _busy Then Return
        Validator.ClearAll(_form)
        Dim username = _txtUser.Text.Trim()
        Dim password = _txtPass.Text
        If username.Length = 0 Then Validator.SetError(_txtUser, "Enter your username.")
        If password.Length = 0 Then Validator.SetError(_txtPass, "Enter your password.")
        If Validator.HasErrors(_form) Then
            Validator.FocusFirstError(_form)
            Return
        End If
        If IsLockedFor(username) Then
            RefreshLockNotice(True)
            ShakeForm()
            Return
        End If

        SetBusy(True)
        Dim result As SignInResult
        Try
            result = Await Task.Run(Function() Auth.SignIn(username, password))
        Catch ex As Exception
            AppLog.Write(ex, "Sign in")
            SetBusy(False)
            _notice.ShowMessage(Db.FriendlyMessage(ex), NoticeKind.Error)
            ShakeForm()
            Return
        End Try

        Select Case result.Status
            Case SignInStatus.Success
                ClearPassword()
                If result.User.MustChangePassword AndAlso Not ReplaceTemporaryPassword() Then
                    SetBusy(False)
                    _notice.ShowMessage("You need to set your own password before using LENSYNC. Log in again when ready.", NoticeKind.Info)
                    _txtPass.Focus()
                    Return
                End If
                DialogResult = DialogResult.OK
                Close()
                Return
            Case SignInStatus.InvalidCredentials
                Dim msg = Auth.GenericInvalid
                If result.AttemptsLeft <= 2 Then
                    msg &= $" {result.AttemptsLeft} {If(result.AttemptsLeft = 1, "try", "tries")} left before a {Passwords.LockMinutes}-minute lock."
                End If
                _notice.ShowMessage(msg, NoticeKind.Error)
            Case SignInStatus.Locked
                _lockedUser = username
                _lockedUntil = DateTime.Now.AddSeconds(result.SecondsLocked)
                _lockTimer.Start()
                RefreshLockNotice(True)
            Case SignInStatus.Inactive
                _notice.ShowMessage("This account is deactivated. Please contact the administrator.", NoticeKind.Error)
        End Select
        SetBusy(False)
        ClearPassword()
        _txtPass.Focus()
        ShakeForm()
    End Sub

    ''' <summary>First sign-in with the temporary password: must set a new one before entering.</summary>
    Private Function ReplaceTemporaryPassword() As Boolean
        Using dlg As New ChangePasswordDialog(forced:=True)
            If dlg.ShowCard(Me) = DialogResult.OK Then Return True
        End Using
        Auth.SignOut("Left the first log-in password change")
        Return False
    End Function

    Private Function IsLockedFor(username As String) As Boolean
        Return _lockedUser IsNot Nothing AndAlso String.Equals(_lockedUser, username, StringComparison.OrdinalIgnoreCase) AndAlso
               DateTime.Now < _lockedUntil
    End Function

    Private Sub RefreshLockNotice(animate As Boolean)
        If _lockedUser Is Nothing Then
            _lockTimer.Stop()
            Return
        End If
        Dim left = _lockedUntil - DateTime.Now
        If left.TotalSeconds <= 0 Then
            _lockTimer.Stop()
            _lockedUser = Nothing
            _notice.ShowMessage("You can try logging in again.", NoticeKind.Info)
            Return
        End If
        Dim clock = $"{CInt(Math.Floor(left.TotalMinutes))}:{left.Seconds:00}"
        _notice.ShowMessage($"Too many failed attempts. For your security, try again in {clock}.", NoticeKind.Error, animate)
    End Sub

    Private Sub SetBusy(busy As Boolean)
        _busy = busy
        _btnLogIn.Enabled = Not busy
        _lnkForgot.Enabled = Not busy
        _txtUser.Enabled = Not busy
        _txtPass.Enabled = Not busy
        _btnLogIn.Text = If(busy, "Logging in...", LogInText)
        UseWaitCursor = busy
    End Sub

    Private Sub ShakeForm()
        Dim restX = Math.Max(Theme.Dpi(24), (_pane.ClientSize.Width - _form.Width) \ 2)
        Dim amplitude = Theme.Dpi(8)
        _shakeTween.Start(Theme.ShakeMs,
            Sub(t) _form.Left = restX + CInt(amplitude * Easing.Shake(t)),
            Sub() _form.Left = restX)
    End Sub

    ' ---------------------------------------------------------------- forgot password
    Private Sub OnForgotClick(sender As Object, e As EventArgs)
        If _busy Then Return
        Using dlg As New ForgotPasswordDialog(_txtUser.Text.Trim())
            If dlg.ShowCard(Me) = DialogResult.OK Then
                _lockedUser = Nothing
                _lockTimer.Stop()
                _notice.ShowMessage("Password changed. Log in with your new password.", NoticeKind.Success)
                ClearPassword()
                _txtPass.Focus()
            End If
        End Using
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _lockTimer.Dispose()
            _shakeTween.Dispose()
            _noticeTween.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    ' ==================================================================== brand panel
    ''' <summary>
    ''' Left half of the sign-in screen. An ink gradient with soft light, lens rings and a fading dot grid (cached
    ''' in a bitmap, redrawn only on resize); over it the LENSYNC logo and date, a headline, what the system does,
    ''' and the studio's logo / name / address in a frosted card. Each piece fades in and rises into place.
    ''' </summary>
    Private NotInheritable Class BrandPanel
        Inherits Control

        Private Const Eyebrow As String = "BILLING FOR PHOTOGRAPHY STUDIOS"
        Private Const HeadlineTop As String = "Every shoot,"
        Private Const HeadlineBottom As String = "billed in focus."
        Private Const Tagline As String = "Bookings, billing, payments and sales reports for your studio, kept accurate and in one place."
        Private Shared ReadOnly Features As Tuple(Of LineIcon, String, String)() = {
            Tuple.Create(LineIcon.Bookings, "Bookings and schedules", "Shoots, downpayments and walk-ins in one list."),
            Tuple.Create(LineIcon.AddService, "Billing and receipts", "Cash, GCash or Maya, with a printed receipt."),
            Tuple.Create(LineIcon.Reports, "Sales reports", "Daily sales and summaries, ready to print.")
        }

        Private ReadOnly _tween As New Tween()
        Private _t As Double            ' 0..1 over the opening animation; stays 1 afterwards
        Private _studio As String = "LENSYNC Photo Studio"
        Private _address As String = ""
        Private _logo As Image          ' the studio's own logo (owned here)
        Private _background As Bitmap

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            BackColor = Theme.Ink
            _t = 1
        End Sub

        Public Sub Animate()
            _t = 0
            ' Staggered pieces need longer than one control's 220 ms open.
            _tween.Start(1000, Sub(t)
                                   _t = t
                                   Invalidate()
                               End Sub)
        End Sub

        Public Sub SetStudio(name As String, address As String, logo As Image)
            If Not String.IsNullOrWhiteSpace(name) Then _studio = name.Trim()
            _address = If(address, "").Trim()
            _logo?.Dispose()
            _logo = logo
            Invalidate()
        End Sub

        ''' <summary>Eased progress (0..1) of one piece that starts <paramref name="delay"/> into the animation.</summary>
        Private Function Progress(delay As Double) As Single
            Dim x = Math.Max(0.0, Math.Min(1.0, (_t - delay) / 0.5))
            Return CSng(Easing.OutCubic(x))
        End Function

        ''' <summary>A color faded in from the ink behind it (GDI text has no alpha).</summary>
        Private Shared Function Fade(c As Color, p As Single) As Color
            Return Theme.Blend(Theme.Ink, c, p)
        End Function

        Private Shared Function Rise(p As Single) As Integer
            Return CInt((1 - p) * Theme.Dpi(16))
        End Function

        ' ------------------------------------------------------------ background
        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            _background?.Dispose()
            _background = Nothing
        End Sub

        Private Sub EnsureBackground()
            Dim w = Width, h = Height
            If w <= 0 OrElse h <= 0 Then Return
            If _background IsNot Nothing Then Return
            _background = New Bitmap(w, h)
            Using g = Graphics.FromImage(_background)
                g.SmoothingMode = SmoothingMode.AntiAlias
                Using lg As New LinearGradientBrush(New Rectangle(0, 0, w, h), Theme.InkDeep, Theme.Charcoal, LinearGradientMode.ForwardDiagonal)
                    lg.InterpolationColors = New ColorBlend() With {
                        .Colors = {Theme.InkDeep, Theme.Ink, Theme.Charcoal},
                        .Positions = {0.0F, 0.6F, 1.0F}}
                    g.FillRectangle(lg, 0, 0, w, h)
                End Using

                ' Soft light: top-right and bottom-left.
                Dim big As Single = Math.Max(w, h)
                DrawGlow(g, New PointF(w * 0.95F, h * 0.05F), big * 0.55F, 26)
                DrawGlow(g, New PointF(w * 0.02F, h * 1.0F), big * 0.6F, 18)

                ' Lens rings, bottom-right, mostly outside the panel; one brighter, like a focus ring.
                Dim c As New PointF(w * 1.02F, h * 0.92F)
                Dim baseR As Single = Math.Min(w, h)
                For i = 0 To 5
                    Dim r = baseR * (0.14F + i * 0.1F)
                    Dim ringColor = Color.FromArgb(If(i = 2, 70, 22), Theme.White)
                    Using p As New Pen(ringColor, If(i = 2, Theme.Dpi(1.5F), 1.0F))
                        g.DrawEllipse(p, c.X - r, c.Y - r, r * 2, r * 2)
                    End Using
                Next

                ' Dot grid that fades out towards the bottom-left.
                Dim stepPx = Theme.Dpi(22)
                Dim dot = Theme.Dpi(1.6F)
                Using b As New SolidBrush(Theme.White)
                    For y = stepPx \ 2 To h Step stepPx
                        For x = stepPx \ 2 To w Step stepPx
                            Dim a = CInt(34 * (x / CSng(w)) * (1 - y / CSng(h)))
                            If a < 3 Then Continue For
                            b.Color = Color.FromArgb(a, Theme.White)
                            g.FillEllipse(b, x - dot / 2, y - dot / 2, dot, dot)
                        Next
                    Next
                End Using
            End Using
        End Sub

        Private Shared Sub DrawGlow(g As Graphics, center As PointF, radius As Single, alpha As Integer)
            Using path As New GraphicsPath()
                path.AddEllipse(center.X - radius, center.Y - radius, radius * 2, radius * 2)
                Using b As New PathGradientBrush(path)
                    b.CenterPoint = center
                    b.CenterColor = Color.FromArgb(alpha, Theme.White)
                    b.SurroundColors = {Color.FromArgb(0, Theme.White)}
                    ' Ease the falloff so the light has no visible edge.
                    b.Blend = New Blend() With {.Factors = {0.0F, 0.25F, 0.65F, 1.0F}, .Positions = {0.0F, 0.4F, 0.75F, 1.0F}}
                    g.FillPath(b, path)
                End Using
            End Using
        End Sub

        ' ------------------------------------------------------------ paint
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            EnsureBackground()
            If _background IsNot Nothing Then g.DrawImageUnscaled(_background, 0, 0) Else g.Clear(Theme.Ink)
            Gfx.HighQuality(g)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic

            Dim w = Width
            Dim h = Height
            Dim pad = If(w < Theme.Dpi(520), Theme.Dpi(36), Theme.Dpi(64))
            Dim contentW = Math.Max(0, Math.Min(w - pad * 2, Theme.Dpi(470)))
            Const oneLine As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or
                                               TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis

            ' 1) Logo lockup top-left, today's date top-right.
            Dim top = Theme.Dpi(48)
            Dim pLogo = Progress(0)
            Dim markS = Theme.Dpi(48)
            DrawAppMark(g, New Rectangle(pad, top, markS, markS), pLogo)
            Dim wordX = pad + markS + Theme.Dpi(16)
            Dim wordTracking = Theme.Dpi(4.0F)
            Dim wordW = Gfx.MeasureTracked(g, "LENSYNC", Theme.TitleSmall, wordTracking)
            Gfx.DrawTracked(g, "LENSYNC", Theme.TitleSmall, Fade(Theme.White, pLogo), wordX,
                            top + (markS - Theme.TitleSmall.Height) \ 2, wordTracking)
            Dim tracking = Theme.Dpi(2.0F)
            Dim today = DateTime.Now.ToString("ddd · dd MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant()
            Dim todayW = Gfx.MeasureTracked(g, today, Theme.Caption, tracking)
            If wordX + wordW + Theme.Dpi(24) + todayW <= w - pad Then
                Gfx.DrawTracked(g, today, Theme.Caption, Fade(Theme.Silver, pLogo), w - pad,
                                top + (markS - Theme.Caption.Height) \ 2, tracking, StringAlignment.Far)
            End If

            ' 2) Studio card at the bottom.
            Dim cardH = Theme.Dpi(72)
            Dim cardBottom = h - Theme.Dpi(44)
            Dim pCard = Progress(0.5)
            Dim cardRect As New Rectangle(pad, cardBottom - cardH + Rise(pCard), Math.Min(contentW, Theme.Dpi(380)), cardH)
            DrawStudioCard(g, cardRect, pCard)
            Dim areaBottom = cardBottom - cardH - Theme.Dpi(32)
            Dim areaTop = top + markS + Theme.Dpi(32)
            Dim avail = areaBottom - areaTop

            ' 3) Hero block, centered in the space between. The big headline steps down on a narrow
            '    panel; the feature list, then the tagline, give way on a short one.
            Dim headFont = Theme.Display
            If Math.Max(TextWidth(g, HeadlineTop, headFont), TextWidth(g, HeadlineBottom, headFont)) > contentW Then
                headFont = Theme.TitleLarge
            End If
            Dim lineH = headFont.Height
            Dim eyebrowH = Theme.Caption.Height
            Dim bodyH = TextRenderer.MeasureText(g, Tagline, Theme.Body, New Size(contentW, 0),
                                                 TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix).Height
            Dim rowH = Theme.Dpi(44)
            Dim rowGap = Theme.Dpi(16)
            Dim featuresH = Features.Length * rowH + (Features.Length - 1) * rowGap
            Dim heroH = eyebrowH + Theme.Dpi(16) + lineH * 2
            Dim showBody = heroH + Theme.Dpi(18) + bodyH <= avail
            If showBody Then heroH += Theme.Dpi(18) + bodyH
            Dim showFeatures = heroH + Theme.Dpi(40) + featuresH <= avail
            If showFeatures Then heroH += Theme.Dpi(40) + featuresH
            Dim y = areaTop + Math.Max(0, (avail - heroH) \ 2)

            Dim p = Progress(0.08)
            Gfx.DrawTracked(g, Eyebrow, Theme.Caption, Fade(Theme.Silver, p), pad, y + Rise(p), tracking)
            y += eyebrowH + Theme.Dpi(16)

            p = Progress(0.14)
            TextRenderer.DrawText(g, HeadlineTop, headFont, New Rectangle(pad - Theme.Dpi(2), y + Rise(p), contentW, lineH),
                                  Fade(Theme.White, p), oneLine)
            TextRenderer.DrawText(g, HeadlineBottom, headFont, New Rectangle(pad - Theme.Dpi(2), y + lineH + Rise(p), contentW, lineH),
                                  Fade(Theme.Silver, p), oneLine)
            y += lineH * 2

            If showBody Then
                y += Theme.Dpi(18)
                p = Progress(0.22)
                TextRenderer.DrawText(g, Tagline, Theme.Body, New Rectangle(pad, y + Rise(p), contentW, bodyH),
                                      Fade(Theme.Silver, p), TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix)
                y += bodyH
            End If

            If showFeatures Then
                y += Theme.Dpi(40)
                For i = 0 To Features.Length - 1
                    p = Progress(0.3 + i * 0.08)
                    DrawFeature(g, Features(i), New Rectangle(pad, y + Rise(p), contentW, rowH), p)
                    y += rowH + rowGap
                Next
            End If
        End Sub

        Private Shared Function TextWidth(g As Graphics, text As String, font As Font) As Integer
            Return TextRenderer.MeasureText(g, text, font, New Size(Integer.MaxValue, Integer.MaxValue),
                                            TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding).Width
        End Function

        ''' <summary>The LENSYNC logo on a white rounded tile (the shutter is dark, so it needs a light ground on ink).</summary>
        Private Shared Sub DrawAppMark(g As Graphics, r As Rectangle, p As Single)
            Using path = Gfx.RoundedRect(New RectangleF(r.X, r.Y, r.Width, r.Height), Theme.Dpi(12.0F))
                Using b As New SolidBrush(Fade(Theme.White, p))
                    g.FillPath(b, path)
                End Using
            End Using
            Dim inset = Theme.Dpi(5)
            Dim logoRect As New Rectangle(r.X + inset, r.Y + inset, r.Width - inset * 2, r.Height - inset * 2)
            If Brand.Logo IsNot Nothing Then
                DrawFaded(g, Brand.Logo, logoRect, p)
            Else
                Gfx.DrawBrandMark(g, logoRect, Theme.Ink, Theme.Dpi(1.5F))
            End If
        End Sub

        ''' <summary>Draws an image scaled into <paramref name="r"/> at opacity <paramref name="p"/>.</summary>
        Private Shared Sub DrawFaded(g As Graphics, img As Image, r As Rectangle, p As Single)
            If p >= 0.999F Then
                g.DrawImage(img, r)
                Return
            End If
            If p <= 0.001F Then Return
            Using attrs As New Imaging.ImageAttributes()
                attrs.SetColorMatrix(New Imaging.ColorMatrix() With {.Matrix33 = p})
                g.DrawImage(img, r, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attrs)
            End Using
        End Sub

        ''' <summary>A rounded frosted-glass rectangle (alpha scaled by the fade-in).</summary>
        Private Shared Sub DrawGlass(g As Graphics, r As Rectangle, radius As Single, p As Single)
            Using path = Gfx.RoundedRect(New RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), radius)
                Using b As New SolidBrush(Color.FromArgb(CInt(Theme.GlassOnInk.A * p), Theme.GlassOnInk))
                    g.FillPath(b, path)
                End Using
                Using pen As New Pen(Color.FromArgb(CInt(Theme.GlassBorderOnInk.A * p), Theme.GlassBorderOnInk), 1.0F)
                    g.DrawPath(pen, path)
                End Using
            End Using
        End Sub

        Private Shared Sub DrawFeature(g As Graphics, feature As Tuple(Of LineIcon, String, String), r As Rectangle, p As Single)
            Dim chip As New Rectangle(r.X, r.Y, r.Height, r.Height)
            DrawGlass(g, chip, Theme.Dpi(12.0F), p)
            Dim s = Theme.Dpi(18.0F)
            Gfx.DrawLineIcon(g, feature.Item1, New RectangleF(chip.X + (chip.Width - s) / 2, chip.Y + (chip.Height - s) / 2, s, s),
                             Fade(Theme.White, p), Theme.Dpi(1.5F))
            Dim textX = chip.Right + Theme.Dpi(16)
            Dim textW = Math.Max(0, r.Right - textX)
            Dim titleH = Theme.BodyBold.Height
            Dim descH = Theme.Label.Height
            Dim textTop = r.Y + (r.Height - titleH - descH - Theme.Dpi(2)) \ 2
            Const flags As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or
                                             TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis
            TextRenderer.DrawText(g, feature.Item2, Theme.BodyBold, New Rectangle(textX, textTop, textW, titleH), Fade(Theme.White, p), flags)
            TextRenderer.DrawText(g, feature.Item3, Theme.Label, New Rectangle(textX, textTop + titleH + Theme.Dpi(2), textW, descH),
                                  Fade(Theme.Silver, p), flags)
        End Sub

        ''' <summary>Studio logo (or the lens mark), name and address in a frosted card.</summary>
        Private Sub DrawStudioCard(g As Graphics, r As Rectangle, p As Single)
            DrawGlass(g, r, Theme.Dpi(16.0F), p)
            Dim inner = Theme.Dpi(14)
            Dim logoS = r.Height - inner * 2
            Dim logoRect As New Rectangle(r.X + inner, r.Y + inner, logoS, logoS)
            If _logo IsNot Nothing Then
                Using path = Gfx.RoundedRect(New RectangleF(logoRect.X, logoRect.Y, logoS, logoS), Theme.Dpi(10.0F))
                    Using b As New SolidBrush(Fade(Theme.White, p))
                        g.FillPath(b, path)
                    End Using
                End Using
                Dim fit = logoS - Theme.Dpi(8)
                Dim scale = Math.Min(fit / CSng(_logo.Width), fit / CSng(_logo.Height))
                Dim lw = CInt(_logo.Width * scale), lh = CInt(_logo.Height * scale)
                DrawFaded(g, _logo, New Rectangle(logoRect.X + (logoS - lw) \ 2, logoRect.Y + (logoS - lh) \ 2, lw, lh), p)
            Else
                DrawGlass(g, logoRect, Theme.Dpi(10.0F), p)
                Dim m = logoS * 0.56F
                Gfx.DrawBrandMark(g, New RectangleF(logoRect.X + (logoS - m) / 2, logoRect.Y + (logoS - m) / 2, m, m),
                                  Fade(Theme.Silver, p), Theme.Dpi(1.3F))
            End If

            Dim textX = logoRect.Right + Theme.Dpi(14)
            Dim textW = Math.Max(0, r.Right - inner - textX)
            Dim nameH = Theme.BodyBold.Height
            Dim addrH = If(_address.Length > 0, Theme.Label.Height, 0)
            Dim textTop = r.Y + (r.Height - nameH - addrH - If(addrH > 0, Theme.Dpi(2), 0)) \ 2
            Const flags As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or
                                             TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis
            TextRenderer.DrawText(g, _studio, Theme.BodyBold, New Rectangle(textX, textTop, textW, nameH), Fade(Theme.White, p), flags)
            If addrH > 0 Then
                TextRenderer.DrawText(g, _address, Theme.Label, New Rectangle(textX, textTop + nameH + Theme.Dpi(2), textW, addrH),
                                      Fade(Theme.Silver, p), flags)
            End If
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _tween.Dispose()
                _background?.Dispose()
                _logo?.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Class
