Option Strict On
Option Explicit On
Option Infer On

Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Globalization
Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.UI
Imports LenSync.UI.Controls
Imports LenSync.UI.Dialogs

''' <summary>
''' Sign-in screen, full window, laid out like a web page on one navy stage (<see cref="LoginStage"/>):
''' a top bar (logo, LENSYNC, live date and time, window buttons), a hero on the left (headline, what the system does,
''' feature chips), a white card on the right with the form (studio, Welcome back, Username, Password, Forgot password,
''' Log in), and a footer. Soft out-of-focus lights drift slowly behind everything; the pieces fade in and the card
''' rises into place when the screen opens. The same layout is used by the other two LenSync systems' sign-in screens.
''' Closes with DialogResult.OK once a user is signed in (and has replaced a temporary password).
''' </summary>
Public Class LoginForm
    Inherits BorderlessWindow

    Private Const CardWidth As Integer = 440
    Private Const CardPad As Integer = 40
    Private Const CardMargin As Integer = 12     ' least room kept between the card and the top bar / footer line
    Private Const NoticeHeight As Integer = 50
    Private Const NoticeGap As Integer = 14

    Private ReadOnly _stage As New LoginStage()
    Private ReadOnly _card As New LoginCard()
    Private ReadOnly _windowButtons As New WindowButtons()
    Private ReadOnly _lblUser As New Label()
    Private ReadOnly _lblPass As New Label()
    Private ReadOnly _capsHint As New Label()
    Private ReadOnly _txtUser As New LsTextBox()
    Private ReadOnly _txtPass As New LsTextBox()
    Private ReadOnly _lnkForgot As New LinkLabel()
    Private ReadOnly _notice As New InlineNotice()
    Private ReadOnly _btnLogIn As New LoginButton()
    Private ReadOnly _lblNoAccount As New Label()
    Private ReadOnly _lockTimer As New Timer() With {.Interval = 500}
    Private ReadOnly _introTween As New Tween()
    Private ReadOnly _shakeTween As New Tween()
    Private ReadOnly _noticeTween As New Tween()
    Private _noticeSlot As Double
    Private _intro As Double = 1
    Private _shakeX As Integer
    Private _cardRestX As Integer

    Private _lockedUser As String
    Private _lockedUntil As DateTime
    Private _busy As Boolean

    Public Sub New()
        AutoScaleMode = AutoScaleMode.None
        Text = "LENSYNC - Log in"
        Brand.ApplyIcon(Me)
        BackColor = Theme.Ink
        Font = Theme.Body
        StartPosition = FormStartPosition.CenterScreen
        Dim wa = Screen.PrimaryScreen.WorkingArea
        Size = New Size(Math.Min(Theme.Dpi(1100), wa.Width), Math.Min(Theme.Dpi(700), wa.Height))
        MinimumSize = New Size(Math.Min(Theme.Dpi(900), wa.Width), Math.Min(Theme.Dpi(600), wa.Height))
        ' Opens full window like the main window; restoring it gives a centered 1100 x 700 window.
        WindowState = FormWindowState.Maximized
        ConfirmOnExit = False
        KeyPreview = True
        DoubleBuffered = True
        BuildLayout()
    End Sub

    Private Sub BuildLayout()
        _card.Stage = _stage
        Controls.Add(_stage)
        _stage.Controls.Add(_card)
        _stage.Controls.Add(_windowButtons)
        _windowButtons.OnDark = True
        _windowButtons.BringToFront()
        ' The top bar moves the window (it has no title bar); double-click maximizes / restores like one.
        AddHandler _stage.MouseDown, Sub(s, e) If _stage.IsCaption(e.Location) Then CaptionMouseDown(e)

        StyleLabel(_lblUser, "Username")
        StyleLabel(_lblPass, "Password")
        _capsHint.Text = "Caps Lock is on"
        _capsHint.Font = Theme.LabelBold
        _capsHint.ForeColor = Theme.Ink
        _capsHint.BackColor = Theme.White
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
        _lnkForgot.BackColor = Theme.White
        _lnkForgot.LinkColor = Theme.GoldText
        _lnkForgot.ActiveLinkColor = Theme.Ink
        _lnkForgot.VisitedLinkColor = Theme.GoldText
        _lnkForgot.DisabledLinkColor = Theme.Silver
        _lnkForgot.LinkBehavior = LinkBehavior.HoverUnderline

        _btnLogIn.Height = Theme.Dpi(50)
        AcceptButton = _btnLogIn

        ' LENSYNC has no self sign-up: the administrator creates accounts in Settings.
        _lblNoAccount.Text = "No account yet? Ask your studio administrator."
        _lblNoAccount.Font = Theme.Hint
        _lblNoAccount.ForeColor = Theme.Slate
        _lblNoAccount.BackColor = Theme.White
        _lblNoAccount.TextAlign = ContentAlignment.MiddleCenter

        _card.Controls.AddRange({_lblUser, _capsHint, _txtUser, _lblPass, _txtPass, _lnkForgot, _notice, _btnLogIn, _lblNoAccount})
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
        lbl.BackColor = Theme.White
        lbl.AutoSize = False
        lbl.TextAlign = ContentAlignment.BottomLeft
    End Sub

    ' ---------------------------------------------------------------- layout
    Protected Overrides Sub OnLayout(e As LayoutEventArgs)
        MyBase.OnLayout(e)
        If _stage Is Nothing Then Return
        _stage.Bounds = ClientRectangle
        _windowButtons.Location = New Point(_stage.Width - _windowButtons.Width, 0)
        ' The card must fit between the top bar and the footer WITH an error notice open (the notice adds a slot below
        ' the fields). On a short window the spacing tightens first, then the studio row gives way.
        Dim avail = _stage.Height - Theme.Dpi(LoginStage.BarHeight) - Theme.Dpi(LoginStage.FooterHeight) - Theme.Dpi(CardMargin) * 2
        Dim fullSlot = Theme.Dpi(NoticeHeight + NoticeGap)
        If LayoutCard(True, False) + fullSlot > avail AndAlso LayoutCard(True, True) + fullSlot > avail Then LayoutCard(False, True)
        LayoutStage()
    End Sub

    ''' <summary>Positions the card's controls; returns the card's resting height (without the notice slot).</summary>
    Private Function LayoutCard(showStudio As Boolean, compact As Boolean) As Integer
        Dim pad = Theme.Dpi(CardPad)
        Dim fw = Theme.Dpi(CardWidth) - pad * 2
        ' Compact = less air above/below and between the blocks (short windows); the fields themselves keep their size.
        Dim vPad = If(compact, Theme.Dpi(28), pad)
        Dim y = vPad
        _card.ShowStudio = showStudio
        _card.StudioTop = y
        If showStudio Then y += Theme.Dpi(LoginCard.StudioRow) + Theme.Dpi(If(compact, 18, 30))
        _card.HeadingTop = y
        y += Theme.TitleLarge.Height + Theme.Dpi(2)
        _card.SubtitleTop = y
        _card.SubtitleHeight = TextRenderer.MeasureText(LoginCard.Subtitle, Theme.Body, New Size(fw, 0),
                                                        TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding).Height
        y += _card.SubtitleHeight + Theme.Dpi(If(compact, 18, 28))

        Dim labelH = Theme.LabelBold.Height + Theme.Dpi(4)
        Dim fieldH = Theme.Dpi(46)
        Dim errorRoom = Theme.Dpi(28)   ' Validator draws its message line here
        _lblUser.Bounds = New Rectangle(pad, y, fw, labelH)
        _txtUser.Bounds = New Rectangle(pad, _lblUser.Bottom + Theme.Dpi(6), fw, fieldH)
        y = _txtUser.Bottom + errorRoom
        _lblPass.Bounds = New Rectangle(pad, y, fw \ 2, labelH)
        _capsHint.Bounds = New Rectangle(pad + fw \ 2, y, fw - fw \ 2, labelH)
        _txtPass.Bounds = New Rectangle(pad, _lblPass.Bottom + Theme.Dpi(6), fw, fieldH)
        ' "Forgot password?" sits on the right of the password's message line (that message is short, on the left).
        _lnkForgot.Location = New Point(pad + fw - _lnkForgot.Width, _txtPass.Bottom + Theme.Dpi(6))
        y = Math.Max(_txtPass.Bottom + errorRoom, _lnkForgot.Bottom) + Theme.Dpi(14)

        ' The notice opens a slot only while it is shown; the button glides down/up as the slot grows/shrinks.
        Dim noticeH = Theme.Dpi(NoticeHeight)
        Dim slot = CInt(Theme.Dpi(NoticeHeight + NoticeGap) * Easing.OutCubic(_noticeSlot))
        _notice.Bounds = New Rectangle(pad, y, fw, Math.Max(1, Math.Min(noticeH, slot)))
        y += slot
        _btnLogIn.Bounds = New Rectangle(pad, y, fw, _btnLogIn.Height)
        y = _btnLogIn.Bottom + Theme.Dpi(If(compact, 16, 24))
        _card.DividerTop = y
        y += Theme.Dpi(If(compact, 12, 18))
        Dim hintH = Theme.Hint.Height + Theme.Dpi(4)
        _lblNoAccount.Bounds = New Rectangle(pad, y, fw, hintH)
        y = _lblNoAccount.Bottom + vPad - Theme.Dpi(6)

        _card.Size = New Size(Theme.Dpi(CardWidth), y)
        _card.Invalidate()
        Return y - slot
    End Function

    ''' <summary>Card on the right and hero on the left of a centered content column; card alone when narrow.</summary>
    Private Sub LayoutStage()
        Dim w = _stage.Width
        Dim h = _stage.Height
        Dim side = If(w < Theme.Dpi(1100), Theme.Dpi(40), Theme.Dpi(64))
        Dim cw = _card.Width
        Dim slot = CInt(Theme.Dpi(NoticeHeight + NoticeGap) * Easing.OutCubic(_noticeSlot))
        Dim restingH = _card.Height - slot
        Dim areaTop = Theme.Dpi(LoginStage.BarHeight)
        Dim areaBottom = h - Theme.Dpi(LoginStage.FooterHeight)
        ' Centered on the height WITHOUT the notice, so the fields never jump when a message appears.
        Dim restTop = areaTop + Math.Max(0, (areaBottom - areaTop - restingH) \ 2)

        If w >= Theme.Dpi(1000) Then
            Dim contentW = Math.Min(w - side * 2, Theme.Dpi(1160))
            Dim left = (w - contentW) \ 2
            _cardRestX = left + contentW - cw
            Dim heroW = Math.Min(Theme.Dpi(540), _cardRestX - Theme.Dpi(72) - left)
            _stage.HeroBounds = New Rectangle(left, restTop, Math.Max(0, heroW), restingH)
        Else
            _cardRestX = (w - cw) \ 2
            _stage.HeroBounds = Rectangle.Empty
        End If
        _stage.Side = side

        ' If the open notice would push the card onto the footer, the card rises just enough to stay clear of it.
        Dim cardTop = Math.Max(areaTop, Math.Min(restTop, areaBottom - Theme.Dpi(CardMargin) - _card.Height))
        Dim p = CardProgress()
        _card.Location = New Point(_cardRestX + _shakeX, cardTop + CInt((1 - p) * Theme.Dpi(40)))
        _stage.SetCard(_card.Bounds)
    End Sub

    Private Function CardProgress() As Double
        Return Easing.OutCubic(Math.Max(0.0, Math.Min(1.0, (_intro - 0.12) / 0.55)))
    End Function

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

    ' ---------------------------------------------------------------- startup
    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _intro = 0
        _stage.Intro = 0
        _introTween.Start(1200,
            Sub(t)
                _intro = t
                _stage.Intro = t
                PerformLayout()
                _stage.Invalidate()
            End Sub)
        _stage.StartMotion()
        _txtUser.Focus()

        ' Studio name / address / logo for the card. A failure only leaves the defaults (no database status here).
        Dim studio As String = Nothing
        Dim address As String = Nothing
        Dim logo As Image = Nothing
        Await Task.Run(
            Sub()
                Try
                    studio = AppSettings.GetValue(AppSettings.BusinessName)
                    address = AppSettings.GetValue(AppSettings.Address)
                    Dim logoPath = AppSettings.GetValue(AppSettings.LogoPath)
                    If Not String.IsNullOrEmpty(logoPath) AndAlso IO.File.Exists(logoPath) Then logo = StudioAdmin.LoadImageCopy(logoPath)
                Catch ex As Exception
                    AppLog.Write(ex, "Loading studio details for the log-in screen")
                End Try
            End Sub)
        If IsDisposed Then
            logo?.Dispose()
            Return
        End If
        _card.SetStudio(studio, address, logo)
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
        ' A stale "invalid" message goes away once the user starts correcting; the lock notice stays.
        If _clearingByCode Then Return
        If _notice.Visible AndAlso _notice.Kind = NoticeKind.Error AndAlso Not IsLockedFor(_txtUser.Text.Trim()) AndAlso Not _busy Then
            If _notice.Text.StartsWith(Auth.GenericInvalid, StringComparison.Ordinal) Then _notice.HideMessage()
        End If
    End Sub

    ' ---------------------------------------------------------------- sign in
    Private Async Sub OnSignInClick(sender As Object, e As EventArgs)
        If _busy Then Return
        Validator.ClearAll(_card)
        Dim username = _txtUser.Text.Trim()
        Dim password = _txtPass.Text
        If username.Length = 0 Then Validator.SetError(_txtUser, "Enter your username.")
        If password.Length = 0 Then Validator.SetError(_txtPass, "Enter your password.")
        If Validator.HasErrors(_card) Then
            Validator.FocusFirstError(_card)
            Return
        End If
        If IsLockedFor(username) Then
            RefreshLockNotice(True)
            ShakeCard()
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
            ShakeCard()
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
        ShakeCard()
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
        _btnLogIn.Busy = busy
        _lnkForgot.Enabled = Not busy
        _txtUser.Enabled = Not busy
        _txtPass.Enabled = Not busy
        UseWaitCursor = busy
    End Sub

    Private Sub ShakeCard()
        Dim amplitude = Theme.Dpi(8)
        _shakeTween.Start(Theme.ShakeMs,
            Sub(t)
                _shakeX = CInt(amplitude * Easing.Shake(t))
                _card.Left = _cardRestX + _shakeX
                _stage.SetCard(_card.Bounds)
            End Sub,
            Sub()
                _shakeX = 0
                _card.Left = _cardRestX
                _stage.SetCard(_card.Bounds)
            End Sub)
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
            _introTween.Dispose()
            _shakeTween.Dispose()
            _noticeTween.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    ' ==================================================================== stage
    ''' <summary>
    ''' The navy page behind everything: gradient and soft lights (cached per size), slowly drifting out-of-focus
    ''' lights (only their small areas repaint), the top bar with a live clock, the hero, the card's shadow and the
    ''' footer. Text and lights fade in and rise into place while <see cref="Intro"/> runs from 0 to 1.
    ''' </summary>
    Private NotInheritable Class LoginStage
        Inherits Control

        Public Const BarHeight As Integer = 88
        Public Const FooterHeight As Integer = 60

        Private Const Eyebrow As String = "BILLING FOR PHOTOGRAPHY STUDIOS"
        Private Const HeadlineTop As String = "Every shoot,"
        Private Const HeadlineBottom As String = "billed in focus."
        Private Const Tagline As String = "Bookings, billing, payments and sales reports for your studio, kept accurate and in one place."
        Private Const FooterLeft As String = "LENSYNC  ·  Billing and Payment System"
        Private Const FooterRight As String = "Cagayan State University - Aparri"
        Private Shared ReadOnly Chips As Tuple(Of LineIcon, String)() = {
            Tuple.Create(LineIcon.Bookings, "Bookings"),
            Tuple.Create(LineIcon.AddService, "Billing and receipts"),
            Tuple.Create(LineIcon.Reports, "Sales reports")
        }

        Private ReadOnly _motion As New Timer() With {.Interval = 50}
        Private ReadOnly _clock As New Stopwatch()
        Private ReadOnly _motes As New List(Of Mote)()
        Private _lastSeconds As Double
        Private _background As Bitmap   ' gradient and glows
        Private _scene As Bitmap        ' background + shadow + all text: what each light is drawn over
        Private _frame As Bitmap        ' scratch for one light's square
        Private _card As Rectangle
        Private _clockText As String = ""
        Private _clockRect As Rectangle
        Private _intro As Double = 1
        Private _hero As Rectangle
        Private _side As Integer = 64

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            BackColor = Theme.Ink
            AddHandler _motion.Tick, AddressOf OnMotionTick
        End Sub

        Public Property Intro As Double
            Get
                Return _intro
            End Get
            Set(value As Double)
                _intro = value
                DropScene()
            End Set
        End Property

        Public Property HeroBounds As Rectangle
            Get
                Return _hero
            End Get
            Set(value As Rectangle)
                If value = _hero Then Return
                _hero = value
                DropScene()
                Invalidate()
            End Set
        End Property

        Public Property Side As Integer
            Get
                Return _side
            End Get
            Set(value As Integer)
                If value = _side Then Return
                _side = value
                DropScene()
                Invalidate()
            End Set
        End Property

        Private Sub DropScene()
            _scene?.Dispose()
            _scene = Nothing
        End Sub

        Public Function IsCaption(pt As Point) As Boolean
            Return pt.Y < Theme.Dpi(BarHeight)
        End Function

        ''' <summary>Moves the card's shadow with the card (repaints only around the old and new places).</summary>
        Public Sub SetCard(r As Rectangle)
            If r = _card Then Return
            Dim old = _card
            _card = r
            DropScene()
            Dim grow = Theme.Dpi(36)
            Dim area = If(old.IsEmpty, r, Rectangle.Union(old, r))
            area.Inflate(grow, grow)
            Invalidate(area)
        End Sub

        Public Sub StartMotion()
            _clock.Restart()
            _lastSeconds = 0
            _motion.Start()
        End Sub

        ''' <summary>Paints what is behind <paramref name="area"/> (stage coordinates): lets the card draw round corners.</summary>
        Public Sub PaintBehind(g As Graphics, area As Rectangle)
            Dim state = g.Save()
            g.TranslateTransform(-area.X, -area.Y)
            PaintBase(g, area)
            g.Restore(state)
        End Sub

        Private Function Progress(delay As Double) As Single
            Dim x = Math.Max(0.0, Math.Min(1.0, (_intro - delay) / 0.45))
            Return CSng(Easing.OutCubic(x))
        End Function

        ''' <summary>A color faded in from the navy behind it (GDI text has no alpha).</summary>
        Private Shared Function Fade(c As Color, p As Single) As Color
            Return Theme.Blend(Theme.Ink, c, p)
        End Function

        Private Shared Function Rise(p As Single) As Integer
            Return CInt((1 - p) * Theme.Dpi(14))
        End Function

        ' ------------------------------------------------------------ motion
        Private NotInheritable Class Mote
            Public X As Single        ' 0..1 of the width
            Public Y As Single        ' px
            Public Radius As Single
            Public Speed As Single    ' px per second, upwards
            Public Sway As Single
            Public Phase As Single
            Public Alpha As Single
            Public Gold As Boolean
            Public Current As Rectangle   ' where it is now (set by the tick; paint only reads it)
            Public Sprite As Bitmap       ' drawn at its exact size and strength, so painting is a plain copy
        End Class

        Private Sub ClearMotes()
            For Each m In _motes
                m.Sprite?.Dispose()
            Next
            _motes.Clear()
        End Sub

        Private Sub SeedMotes()
            ClearMotes()
            If Width <= 0 OrElse Height <= 0 Then Return
            Dim rnd As New Random(17)
            Dim count = Math.Max(7, Math.Min(12, Width \ Theme.Dpi(130)))
            Dim seconds = _clock.Elapsed.TotalSeconds
            For i = 0 To count - 1
                Dim m As New Mote() With {
                    .X = CSng(rnd.NextDouble()),
                    .Y = CSng(rnd.NextDouble() * Height),
                    .Radius = Theme.Dpi(CSng(18 + rnd.NextDouble() * 46)),
                    .Speed = Theme.Dpi(CSng(5 + rnd.NextDouble() * 9)),
                    .Sway = Theme.Dpi(CSng(10 + rnd.NextDouble() * 24)),
                    .Phase = CSng(rnd.NextDouble() * Math.PI * 2),
                    .Alpha = CSng(0.35 + rnd.NextDouble() * 0.65),
                    .Gold = i Mod 3 = 0}
                m.Current = MoteRect(m, seconds)
                m.Sprite = MakeSprite(If(m.Gold, Theme.Gold, Theme.White), m.Current.Width, m.Alpha)
                _motes.Add(m)
            Next
        End Sub

        Private Function MoteRect(m As Mote, seconds As Double) As Rectangle
            Dim cx = m.X * Width + CSng(Math.Sin(m.Phase + seconds * 0.35) * m.Sway)
            Return New Rectangle(CInt(cx - m.Radius), CInt(m.Y - m.Radius), CInt(m.Radius * 2), CInt(m.Radius * 2))
        End Function

        ''' <summary>Fades lights out near the top bar and the footer, so they never pass behind text or window buttons.</summary>
        Private Function EdgeFade(y As Single) As Single
            Dim top = Theme.Dpi(BarHeight) * 1.2F
            Dim bottom = Height - Theme.Dpi(FooterHeight) * 1.4F
            Dim a = Math.Min(1.0F, Math.Max(0.0F, (y - top) / (Height * 0.18F)))
            Dim b = Math.Min(1.0F, Math.Max(0.0F, (bottom - y) / (Height * 0.14F)))
            Return a * b
        End Function

        Private Sub OnMotionTick(sender As Object, e As EventArgs)
            Dim owner = FindForm()
            If owner Is Nothing OrElse owner.WindowState = FormWindowState.Minimized OrElse Not Visible Then Return
            Dim seconds = _clock.Elapsed.TotalSeconds
            Dim dt = CSng(Math.Min(0.2, seconds - _lastSeconds))
            _lastSeconds = seconds
            If _motes.Count = 0 Then SeedMotes()
            Dim areas As New List(Of Rectangle)(_motes.Count)
            For Each m In _motes
                m.Y -= m.Speed * dt
                If m.Y + m.Radius < 0 Then m.Y = Height + m.Radius
                Dim r = MoteRect(m, seconds)
                Dim area = Rectangle.Union(m.Current, r)
                m.Current = r
                area.Inflate(2, 2)
                areas.Add(area)
            Next
            ' The opening animation repaints everything anyway.
            If _intro >= 1 Then PaintMotesDirect(areas)
            Dim stamp = ClockText()
            If stamp <> _clockText AndAlso Not _clockRect.IsEmpty Then
                DropScene()
                Invalidate(_clockRect)
            End If
        End Sub

        ''' <summary>
        ''' Redraws only the small squares the lights moved through, straight onto the window: each square is put
        ''' together off-screen (scene + lights) and copied in one step. No WM_PAINT per light, which is what keeps an
        ''' idle sign-in screen cheap. The window's DC leaves out child controls, so the card is never touched.
        ''' </summary>
        Private Sub PaintMotesDirect(areas As List(Of Rectangle))
            If Not IsHandleCreated Then Return
            EnsureScene()
            If _scene Is Nothing Then Return
            Using g = CreateGraphics()
                For Each a In areas
                    a.Intersect(ClientRectangle)
                    If a.Width <= 0 OrElse a.Height <= 0 Then Continue For
                    If _frame Is Nothing OrElse _frame.Width < a.Width OrElse _frame.Height < a.Height Then
                        _frame?.Dispose()
                        _frame = New Bitmap(Math.Max(a.Width, Theme.Dpi(200)), Math.Max(a.Height, Theme.Dpi(200)), PixelFormat.Format32bppPArgb)
                    End If
                    Dim local As New Rectangle(0, 0, a.Width, a.Height)
                    Using fg = Graphics.FromImage(_frame)
                        fg.CompositingMode = CompositingMode.SourceCopy
                        fg.DrawImage(_scene, local, a, GraphicsUnit.Pixel)
                        fg.CompositingMode = CompositingMode.SourceOver
                        fg.TranslateTransform(-a.X, -a.Y)
                        DrawMotes(fg, a)
                    End Using
                    g.CompositingMode = CompositingMode.SourceCopy
                    g.DrawImage(_frame, a, local, GraphicsUnit.Pixel)
                Next
            End Using
        End Sub

        Private Shared Function ClockText() As String
            Return DateTime.Now.ToString("ddd, d MMM yyyy  ·  h:mm tt", CultureInfo.InvariantCulture)
        End Function

        ' ------------------------------------------------------------ background (cached)
        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            _background?.Dispose()
            _background = Nothing
            DropScene()
            SeedMotes()
        End Sub

        Private Sub EnsureBackground()
            Dim w = Width, h = Height
            If w <= 0 OrElse h <= 0 OrElse _background IsNot Nothing Then Return
            _background = New Bitmap(w, h, PixelFormat.Format32bppPArgb)
            Using g = Graphics.FromImage(_background)
                Using lg = Gfx.InkBrush(New RectangleF(0, 0, w, h))
                    g.FillRectangle(lg, 0, 0, w, h)
                End Using
                g.SmoothingMode = SmoothingMode.AntiAlias   ' after the fill, so the edges stay solid
                Dim big As Single = Math.Max(w, h)
                Gfx.DrawGlow(g, New PointF(w * 0.8F, h * 0.12F), big * 0.5F, Theme.Gold, 34)
                Gfx.DrawGlow(g, New PointF(w * 0.08F, h * 0.95F), big * 0.55F, Theme.InkLift, 150)
                Gfx.DrawGlow(g, New PointF(w * 0.35F, h * 0.4F), big * 0.35F, Theme.InkLift, 60)
            End Using
        End Sub

        ''' <summary>One out-of-focus light: a soft disc with a slightly brighter rim (no rings).</summary>
        Private Shared Function MakeSprite(c As Color, size As Integer, strength As Single) As Bitmap
            Dim s = Math.Max(4, size)
            Dim bmp As New Bitmap(s, s, PixelFormat.Format32bppPArgb)
            Using g = Graphics.FromImage(bmp)
                g.SmoothingMode = SmoothingMode.AntiAlias
                Using path As New GraphicsPath()
                    path.AddEllipse(1, 1, s - 2, s - 2)
                    Using b As New PathGradientBrush(path)
                        b.CenterColor = Color.FromArgb(CInt(34 * strength), c)
                        b.SurroundColors = {Color.FromArgb(0, c)}
                        b.Blend = New Blend() With {.Factors = {0.0F, 0.45F, 0.85F, 1.0F}, .Positions = {0.0F, 0.3F, 0.65F, 1.0F}}
                        g.FillPath(b, path)
                    End Using
                End Using
            End Using
            Return bmp
        End Function

        ''' <summary>Gradient (cached) and the card's shadow: the part the card's own corners also need.</summary>
        Private Sub PaintBase(g As Graphics, clip As Rectangle)
            EnsureBackground()
            If _background Is Nothing Then Return
            Dim mode = g.CompositingMode
            g.CompositingMode = CompositingMode.SourceCopy
            g.DrawImage(_background, clip, clip, GraphicsUnit.Pixel)
            g.CompositingMode = mode
            If Not _card.IsEmpty Then
                Dim reach = Theme.Dpi(30)
                Dim area = _card
                area.Inflate(reach, reach)
                area.Offset(0, Theme.Dpi(12))
                If area.IntersectsWith(clip) Then DrawCardShadow(g)
            End If
        End Sub

        Private Sub DrawCardShadow(g As Graphics)
            Dim smoothing = g.SmoothingMode
            g.SmoothingMode = SmoothingMode.AntiAlias
            Const layers As Integer = 12
            Dim radius = Theme.Dpi(CSng(LoginCard.Radius))
            For i = layers To 1 Step -1
                Dim grow = Theme.Dpi(2.4F) * i
                Dim r As New RectangleF(_card.X - grow, _card.Y - grow + Theme.Dpi(14.0F), _card.Width + grow * 2, _card.Height + grow * 2)
                Using path = Gfx.RoundedRect(r, radius + grow), b As New SolidBrush(Color.FromArgb(CInt(10 + 4 * (layers - i) / layers), Theme.CardShadowOnInk))
                    g.FillPath(b, path)
                End Using
            Next
            g.SmoothingMode = smoothing
        End Sub

        ' ------------------------------------------------------------ paint
        Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
            ' Everything is painted in OnPaint (the background is a cached bitmap).
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            Dim clip = e.ClipRectangle
            If _intro < 1 Then
                ' Opening: everything moves, so draw it all directly.
                PaintBase(g, clip)
                DrawText(g)
            Else
                ' Settled: copy the cached scene, so a light's small repaint costs almost nothing.
                EnsureScene()
                If _scene Is Nothing Then Return
                Dim mode = g.CompositingMode
                g.CompositingMode = CompositingMode.SourceCopy
                g.DrawImage(_scene, clip, clip, GraphicsUnit.Pixel)
                g.CompositingMode = mode
            End If
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.InterpolationMode = InterpolationMode.Bilinear
            DrawMotes(g, clip)
        End Sub

        Private Sub DrawText(g As Graphics)
            Gfx.HighQuality(g)
            DrawTopBar(g)
            If Not _hero.IsEmpty AndAlso _hero.Width > Theme.Dpi(260) Then DrawHero(g)
            DrawFooter(g)
        End Sub

        Private Sub EnsureScene()
            Dim w = Width, h = Height
            If w <= 0 OrElse h <= 0 OrElse _scene IsNot Nothing Then Return
            ' Opaque format: GDI (ClearType) text on it keeps its pixels.
            _scene = New Bitmap(w, h, PixelFormat.Format32bppRgb)
            Using g = Graphics.FromImage(_scene)
                PaintBase(g, New Rectangle(0, 0, w, h))
                DrawText(g)
            End Using
        End Sub

        Private Sub DrawMotes(g As Graphics, clip As Rectangle)
            Dim p = Progress(0.2)
            For Each m In _motes
                Dim r = m.Current
                If Not r.IntersectsWith(clip) Then Continue For
                Dim a = EdgeFade(m.Y) * p
                If a >= 0.98F Then
                    g.DrawImageUnscaled(m.Sprite, r.X, r.Y)   ' the common case: a plain copy
                ElseIf a > 0.01F Then
                    Gfx.DrawFaded(g, m.Sprite, r, a)
                End If
            Next
        End Sub

        Private Sub DrawTopBar(g As Graphics)
            Dim p = Progress(0)
            Dim cy = Theme.Dpi(46)
            Dim badge = Theme.Dpi(38)
            Brand.DrawBadge(g, New Rectangle(Side, cy - badge \ 2, badge, badge), p)
            Gfx.DrawTracked(g, "LENSYNC", Theme.Section, Fade(Theme.White, p), Side + badge + Theme.Dpi(14),
                            cy - Theme.Section.Height \ 2, Theme.Dpi(3.0F))

            _clockText = ClockText()
            Const flags As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
            Dim sz = TextRenderer.MeasureText(g, _clockText, Theme.Label, New Size(Integer.MaxValue, Integer.MaxValue), flags)
            Dim x = Width - Side - sz.Width
            If x > Side + Theme.Dpi(260) Then
                _clockRect = New Rectangle(x - Theme.Dpi(40), cy - sz.Height \ 2 - 2, sz.Width + Theme.Dpi(42), sz.Height + 4)
                TextRenderer.DrawText(g, _clockText, Theme.Label, New Point(x, cy - sz.Height \ 2), Fade(Theme.OnInkMuted, p), flags)
            Else
                _clockRect = Rectangle.Empty
            End If
        End Sub

        Private Sub DrawHero(g As Graphics)
            Dim hb = HeroBounds
            Dim w = hb.Width
            Const oneLine As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
            Dim headFont = Theme.Hero
            For Each candidate In {Theme.Hero, Theme.Display, Theme.TitleLarge}
                headFont = candidate
                If Math.Max(TextWidth(g, HeadlineTop, candidate), TextWidth(g, HeadlineBottom, candidate)) <= w Then Exit For
            Next
            Dim lineH = headFont.Height
            Dim tagW = Math.Min(w, Theme.Dpi(470))
            Dim tagH = TextRenderer.MeasureText(g, Tagline, Theme.Body, New Size(tagW, 0), TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding).Height
            Dim chipRects = ChipLayout(g, w)
            Dim chipsH = If(chipRects.Count = 0, 0, chipRects(chipRects.Count - 1).Bottom)
            Dim heroH = Theme.Caption.Height + Theme.Dpi(18) + lineH * 2 + Theme.Dpi(20) + tagH + Theme.Dpi(36) + chipsH
            Dim y = hb.Y + Math.Max(0, (hb.Height - heroH) \ 2)
            Dim x = hb.X

            Dim p = Progress(0.1)
            Gfx.DrawTracked(g, Eyebrow, Theme.Caption, Fade(Theme.Gold, p), x, y + Rise(p), Theme.Dpi(2.0F))
            y += Theme.Caption.Height + Theme.Dpi(18)

            p = Progress(0.16)
            TextRenderer.DrawText(g, HeadlineTop, headFont, New Point(x - Theme.Dpi(3), y + Rise(p)), Fade(Theme.White, p), oneLine)
            TextRenderer.DrawText(g, HeadlineBottom, headFont, New Point(x - Theme.Dpi(3), y + lineH + Rise(p)), Fade(Theme.Gold, p), oneLine)
            y += lineH * 2 + Theme.Dpi(20)

            p = Progress(0.24)
            TextRenderer.DrawText(g, Tagline, Theme.Body, New Rectangle(x, y + Rise(p), tagW, tagH), Fade(Theme.OnInkMuted, p),
                                  TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            y += tagH + Theme.Dpi(36)

            For i = 0 To chipRects.Count - 1
                p = Progress(0.32 + i * 0.07)
                Dim r = chipRects(i)
                r.Offset(x, y + Rise(p))
                DrawChip(g, Chips(i), r, p)
            Next
        End Sub

        ''' <summary>Chip rectangles relative to the chip row's top-left; wraps to a new row when the column is narrow.</summary>
        Private Shared Function ChipLayout(g As Graphics, maxW As Integer) As List(Of Rectangle)
            Dim list As New List(Of Rectangle)()
            Dim h = Theme.Dpi(40)
            Dim gap = Theme.Dpi(10)
            Dim cx = 0, cy = 0
            For Each chip In Chips
                Dim cw = Theme.Dpi(14) + Theme.Dpi(16) + Theme.Dpi(10) + TextWidth(g, chip.Item2, Theme.LabelBold) + Theme.Dpi(16)
                If cx > 0 AndAlso cx + cw > maxW Then
                    cx = 0
                    cy += h + gap
                End If
                list.Add(New Rectangle(cx, cy, cw, h))
                cx += cw + gap
            Next
            Return list
        End Function

        Private Shared Sub DrawChip(g As Graphics, chip As Tuple(Of LineIcon, String), r As Rectangle, p As Single)
            Gfx.DrawGlass(g, r, r.Height / 2.0F, p)
            Dim s = Theme.Dpi(16.0F)
            Gfx.DrawLineIcon(g, chip.Item1, New RectangleF(r.X + Theme.Dpi(14), r.Y + (r.Height - s) / 2, s, s), Fade(Theme.Gold, p), Theme.Dpi(1.5F))
            TextRenderer.DrawText(g, chip.Item2, Theme.LabelBold, New Rectangle(r.X + Theme.Dpi(40), r.Y, r.Width - Theme.Dpi(44), r.Height),
                                  Fade(Theme.White, p), TextFormatFlags.NoPrefix Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine)
        End Sub

        Private Sub DrawFooter(g As Graphics)
            Dim p = Progress(0.45)
            Dim top = Height - Theme.Dpi(FooterHeight)
            Using pen As New Pen(Color.FromArgb(CInt(Theme.GlassOnInk.A * p), Theme.GlassOnInk), 1.0F)
                g.DrawLine(pen, Side, top, Width - Side, top)
            End Using
            Dim c = Fade(Theme.Blend(Theme.Ink, Theme.OnInkMuted, 0.8), p)
            Dim r As New Rectangle(Side, top, Width - Side * 2, Theme.Dpi(FooterHeight))
            Const flags As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis
            TextRenderer.DrawText(g, FooterLeft, Theme.Hint, r, c, flags Or TextFormatFlags.Left)
            ' Never under the card: on a very short window the card may still reach the footer band.
            Dim rightW = TextWidth(g, FooterRight, Theme.Hint)
            Dim rightText As New Rectangle(r.Right - rightW, top, rightW, r.Height)
            If r.Width > TextWidth(g, FooterLeft, Theme.Hint) + rightW + Theme.Dpi(40) AndAlso Not rightText.IntersectsWith(_card) Then
                TextRenderer.DrawText(g, FooterRight, Theme.Hint, r, c, flags Or TextFormatFlags.Right)
            End If
        End Sub

        Private Shared Function TextWidth(g As Graphics, text As String, font As Font) As Integer
            Return TextRenderer.MeasureText(g, text, font, New Size(Integer.MaxValue, Integer.MaxValue),
                                            TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding).Width
        End Function

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _motion.Dispose()
                _background?.Dispose()
                ClearMotes()
                _frame?.Dispose()
                _scene?.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

    End Class

    ' ==================================================================== card
    ''' <summary>
    ''' The white sign-in card: the studio (logo, name, address), "Welcome back" and the subtitle are painted here;
    ''' the fields, link, notice and button are child controls placed by LoginForm.LayoutCard. Its rounded corners
    ''' show the stage behind them.
    ''' </summary>
    Private NotInheritable Class LoginCard
        Inherits Panel

        Public Const Radius As Integer = 20
        Public Const StudioRow As Integer = 44
        Public Const Heading As String = "Welcome back"
        Public Const Subtitle As String = "Log in to your LENSYNC account to continue."

        Public Stage As LoginStage
        Public ShowStudio As Boolean = True
        Public StudioTop As Integer
        Public HeadingTop As Integer
        Public SubtitleTop As Integer
        Public SubtitleHeight As Integer
        Public DividerTop As Integer

        Private _studio As String = "LENSYNC Photo Studio"
        Private _address As String = ""
        Private _logo As Image          ' the studio's own logo (owned here)

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw, True)
            BackColor = Theme.White
        End Sub

        Public Sub SetStudio(name As String, address As String, logo As Image)
            If Not String.IsNullOrWhiteSpace(name) Then _studio = name.Trim()
            _address = If(address, "").Trim()
            _logo?.Dispose()
            _logo = logo
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
            If Stage IsNot Nothing Then Stage.PaintBehind(e.Graphics, Bounds) Else e.Graphics.Clear(Theme.Ink)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            Gfx.HighQuality(g)
            Using path = Gfx.RoundedRect(New RectangleF(0, 0, Width, Height), Theme.Dpi(CSng(Radius))), b As New SolidBrush(Theme.White)
                g.FillPath(b, path)
            End Using
            Dim pad = Theme.Dpi(40)
            Dim fw = Width - pad * 2
            If ShowStudio Then DrawStudio(g, New Rectangle(pad, StudioTop, fw, Theme.Dpi(StudioRow)))
            TextRenderer.DrawText(g, Heading, Theme.TitleLarge, New Point(pad - Theme.Dpi(1), HeadingTop), Theme.Ink,
                                  TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            TextRenderer.DrawText(g, Subtitle, Theme.Body, New Rectangle(pad, SubtitleTop, fw, SubtitleHeight + Theme.Dpi(4)),
                                  Theme.Slate, TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            Using p As New Pen(Theme.Mist, Math.Max(1.0F, Theme.Dpi(1.0F)))
                g.DrawLine(p, pad, DividerTop, pad + fw, DividerTop)
            End Using
        End Sub

        ''' <summary>The studio's logo (or the LENSYNC logo) on a soft tile, then its name and address.</summary>
        Private Sub DrawStudio(g As Graphics, r As Rectangle)
            Dim tile As New Rectangle(r.X, r.Y, r.Height, r.Height)
            Using path = Gfx.RoundedRect(New RectangleF(tile.X, tile.Y, tile.Width, tile.Height), Theme.Dpi(12.0F))
                Using b As New SolidBrush(Theme.Snow)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(Theme.Mist, 1.0F)
                    g.DrawPath(p, path)
                End Using
            End Using
            Dim img = If(_logo, Brand.Logo)
            If img IsNot Nothing Then
                Dim fit = tile.Width - Theme.Dpi(10)
                Dim scale = Math.Min(fit / CSng(img.Width), fit / CSng(img.Height))
                Dim lw = CInt(img.Width * scale), lh = CInt(img.Height * scale)
                Dim mode = g.InterpolationMode
                g.InterpolationMode = InterpolationMode.HighQualityBicubic
                g.DrawImage(img, New Rectangle(tile.X + (tile.Width - lw) \ 2, tile.Y + (tile.Height - lh) \ 2, lw, lh))
                g.InterpolationMode = mode
            End If
            Dim textX = tile.Right + Theme.Dpi(14)
            Dim textW = Math.Max(0, r.Right - textX)
            Dim nameH = Theme.BodyBold.Height
            Dim addrH = If(_address.Length > 0, Theme.Label.Height, 0)
            Dim textTop = r.Y + (r.Height - nameH - addrH) \ 2
            Const flags As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or
                                             TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis
            TextRenderer.DrawText(g, _studio, Theme.BodyBold, New Rectangle(textX, textTop, textW, nameH), Theme.Ink, flags)
            If addrH > 0 Then
                TextRenderer.DrawText(g, _address, Theme.Label, New Rectangle(textX, textTop + nameH, textW, addrH), Theme.Slate, flags)
            End If
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _logo?.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

    ' ==================================================================== button
    ''' <summary>
    ''' The gold Log in button: the arrow slides a little on hover; while signing in it reads "Logging in" with three
    ''' dots that bounce in turn (no ripple). Works as the form's AcceptButton.
    ''' </summary>
    Private NotInheritable Class LoginButton
        Inherits Control
        Implements IButtonControl

        Private Const IdleText As String = "Log in"
        Private Const BusyText As String = "Logging in"

        Private ReadOnly _hoverTween As New Tween()
        Private ReadOnly _busyTimer As New Timer() With {.Interval = 40}
        Private ReadOnly _busyClock As New Stopwatch()
        Private _hoverT As Double
        Private _pressed As Boolean
        Private _busy As Boolean
        Private _dialogResult As DialogResult = DialogResult.None

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor Or ControlStyles.Selectable Or
                     ControlStyles.StandardClick, True)
            SetStyle(ControlStyles.StandardDoubleClick, False)
            Font = Theme.Button
            Cursor = Cursors.Hand
            TabStop = True
            Text = IdleText
            AccessibleName = IdleText
            AccessibleRole = AccessibleRole.PushButton
            AddHandler _busyTimer.Tick, Sub() Invalidate()
        End Sub

        Public Property Busy As Boolean
            Get
                Return _busy
            End Get
            Set(value As Boolean)
                If _busy = value Then Return
                _busy = value
                If value Then
                    _busyClock.Restart()
                    _busyTimer.Start()
                Else
                    _busyTimer.Stop()
                End If
                Cursor = If(value, Cursors.WaitCursor, Cursors.Hand)
                AccessibleName = If(value, BusyText, IdleText)
                Invalidate()
            End Set
        End Property

        Public Property DialogResult As DialogResult Implements IButtonControl.DialogResult
            Get
                Return _dialogResult
            End Get
            Set(value As DialogResult)
                _dialogResult = value
            End Set
        End Property

        Public Sub NotifyDefault(value As Boolean) Implements IButtonControl.NotifyDefault
        End Sub

        Public Sub PerformClick() Implements IButtonControl.PerformClick
            If CanSelect Then OnClick(EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnClick(e As EventArgs)
            If _busy Then Return
            MyBase.OnClick(e)
        End Sub

        Private Sub AnimateHover(target As Double)
            Dim from = _hoverT
            _hoverTween.Start(Theme.HoverMs * 2,
                Sub(t)
                    _hoverT = from + (target - from) * Easing.OutCubic(t)
                    Invalidate()
                End Sub)
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            MyBase.OnMouseEnter(e)
            AnimateHover(1)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            _pressed = False
            AnimateHover(0)
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button = MouseButtons.Left Then
                _pressed = True
                Focus()
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            If _pressed Then
                _pressed = False
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnKeyUp(e As KeyEventArgs)
            MyBase.OnKeyUp(e)
            If e.KeyCode = Keys.Space Then PerformClick()
        End Sub

        Protected Overrides Sub OnGotFocus(e As EventArgs)
            MyBase.OnGotFocus(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnLostFocus(e As EventArgs)
            MyBase.OnLostFocus(e)
            _pressed = False
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            Gfx.HighQuality(g)
            Dim body As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
            Dim radius = Theme.Dpi(12.0F)
            Dim hover = If(_busy, 0.0, _hoverT)
            Dim fill = If(_pressed AndAlso Not _busy, Theme.GoldPressed, Theme.Blend(Theme.Gold, Theme.GoldHover, hover))
            Using path = Gfx.RoundedRect(body, radius)
                Using b As New SolidBrush(fill)
                    g.FillPath(b, path)
                End Using
                If Focused AndAlso Not _busy Then
                    Dim inset = Theme.Dpi(3.0F)
                    Dim inner As New RectangleF(body.X + inset, body.Y + inset, body.Width - inset * 2, body.Height - inset * 2)
                    Using innerPath = Gfx.RoundedRect(inner, Math.Max(1.0F, radius - inset)), p As New Pen(Color.FromArgb(170, Theme.Ink), 1.0F)
                        g.DrawPath(p, innerPath)
                    End Using
                End If
            End Using

            Const flags As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
            Dim label = If(_busy, BusyText, IdleText)
            Dim textSize = TextRenderer.MeasureText(g, label, Font, New Size(Integer.MaxValue, Integer.MaxValue), flags)
            Dim tailW = If(_busy, Theme.Dpi(22), Theme.Dpi(16))
            Dim gap = Theme.Dpi(10)
            Dim x = (Width - (textSize.Width + gap + tailW)) \ 2
            Dim cy = Height \ 2 + If(_pressed AndAlso Not _busy, Theme.Dpi(1), 0)
            TextRenderer.DrawText(g, label, Font, New Point(x, cy - textSize.Height \ 2), Theme.Ink, flags)
            Dim tailX = x + textSize.Width + gap

            If _busy Then
                ' Three dots that lift in turn.
                Dim seconds = _busyClock.Elapsed.TotalSeconds
                Dim d = Theme.Dpi(4.5F)
                Using b As New SolidBrush(Theme.Ink)
                    For i = 0 To 2
                        Dim lift = CSng(Math.Max(0.0, Math.Sin(seconds * 7.0 - i * 0.9))) * Theme.Dpi(3.5F)
                        g.FillEllipse(b, tailX + i * Theme.Dpi(8.0F), cy + Theme.Dpi(2.0F) - d / 2 - lift, d, d)
                    Next
                End Using
            Else
                ' Arrow that slides right as the pointer arrives.
                Dim ax = tailX + CSng(Theme.Dpi(4.0F) * hover)
                Dim head = Theme.Dpi(5.0F)
                Using p As New Pen(Theme.Ink, Theme.Dpi(1.8F)) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round, .LineJoin = LineJoin.Round}
                    g.DrawLine(p, ax, cy, ax + tailW, cy)
                    g.DrawLines(p, {New PointF(ax + tailW - head, cy - head), New PointF(ax + tailW, cy), New PointF(ax + tailW - head, cy + head)})
                End Using
            End If
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _hoverTween.Dispose()
                _busyTimer.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Class
