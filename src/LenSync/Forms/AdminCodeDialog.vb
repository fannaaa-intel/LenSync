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
''' Confirms the logged-in Admin before an account gets the Admin role (revision item 17). Emails a 6-digit code on
''' open; when no email can be sent it asks for the Admin's password instead. The save itself runs here
''' (<c>save</c> = UserAdmin.CreateUser/UpdateUser/SetActive with the approval), so a wrong code stays on this card;
''' any other problem closes it with <see cref="Result"/> for the user dialog to show.
''' </summary>
Public Class AdminCodeDialog
    Inherits LsFormDialog

    Private Const BodyWidth As Integer = 360
    Private Const InfoHeight As Integer = 72
    Private Const FieldBlock As Integer = 92
    Private Const NoticeHeight As Integer = 52

    Private ReadOnly _save As Func(Of AdminApproval, AdminResult)
    Private ReadOnly _lblInfo As New Label()
    Private ReadOnly _lblCode As Label
    Private ReadOnly _txtCode As New LsTextBox()
    Private ReadOnly _lblPassword As Label
    Private ReadOnly _txtPassword As New LsTextBox()
    Private ReadOnly _btnResend As New LsButton("Send a new code", ButtonVariant.Ghost)
    Private ReadOnly _notice As New InlineNotice()
    Private _usePassword As Boolean

    ''' <summary>The save result after the card closed with OK (may still hold non-approval errors).</summary>
    Public Property Result As AdminResult

    Public Sub New(personName As String, save As Func(Of AdminApproval, AdminResult), Optional reactivating As Boolean = False)
        MyBase.New("Admin approval", "Confirm it's you",
                   If(reactivating, $"{personName} is an Admin and gets full access back, including Settings and voids.",
                      $"{personName} will get the Admin role: full access, including Settings and voids."),
                   "Confirm", "Cancel", BodyWidth, InfoHeight + FieldBlock + 34 + NoticeHeight)
        _save = save

        _lblInfo.Font = Theme.Body
        _lblInfo.ForeColor = Theme.Charcoal
        _lblInfo.Text = "Sending a 6-digit code to your email..."
        Body.Controls.Add(_lblInfo)

        _lblCode = AddField("6-digit code from your email", _txtCode, LineIcon.Key, False)
        _txtCode.MaxLength = 6
        _txtCode.Placeholder = "000000"
        AddHandler _txtCode.InnerTextBox.KeyPress, AddressOf DigitsOnly
        AddHandler _txtCode.TextChanged, AddressOf OnCodeChanged

        _lblPassword = AddField("Your password", _txtPassword, LineIcon.Lock, True)
        _lblPassword.Visible = False
        _txtPassword.Visible = False

        _btnResend.FitToText()
        AddHandler _btnResend.Click, AddressOf OnResendClick
        Body.Controls.Add(_btnResend)
        Body.Controls.Add(_notice)
        AddHandler Body.Resize, Sub() LayoutBody()
        LayoutBody()
    End Sub

    Private Function AddField(caption As String, box As LsTextBox, icon As LineIcon, password As Boolean) As Label
        Dim lbl As New Label() With {
            .Text = caption, .Font = Theme.LabelBold, .ForeColor = Theme.Charcoal, .TextAlign = ContentAlignment.BottomLeft}
        box.FieldName = caption
        box.Icon = icon
        box.IsPassword = password
        If password Then box.MaxLength = Passwords.MaxLength
        Body.Controls.Add(lbl)
        Body.Controls.Add(box)
        Return lbl
    End Function

    Private Sub LayoutBody()
        Dim w = Body.Width
        _lblInfo.Bounds = New Rectangle(0, 0, w, Theme.Dpi(InfoHeight - 8))
        Dim y = Theme.Dpi(InfoHeight)
        For Each pair In {Tuple.Create(_lblCode, _txtCode), Tuple.Create(_lblPassword, _txtPassword)}
            pair.Item1.Bounds = New Rectangle(0, y, w, Theme.LabelBold.Height + Theme.Dpi(4))
            pair.Item2.Bounds = New Rectangle(0, pair.Item1.Bottom + Theme.Dpi(4), w, Theme.Dpi(42))
        Next
        _btnResend.Location = New Point(-Theme.Dpi(12), y + Theme.Dpi(FieldBlock - 8))
        Dim noticeH = Theme.Dpi(NoticeHeight - 6)
        _notice.Bounds = New Rectangle(0, Body.Height - noticeH, w, noticeH)
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Await RequestCodeAsync(first:=True)
    End Sub

    ' ---------------------------------------------------------------- code request
    Private Async Function RequestCodeAsync(first As Boolean) As Task
        _notice.HideMessage()
        SetBusy(True, "Sending...")
        _btnResend.Enabled = False
        Dim req As AdminCodeRequest
        Try
            req = Await Task.Run(Function() UserAdmin.RequestAdminCode())
        Catch ex As Exception
            AppLog.Write(ex, "AdminCodeDialog.RequestCode")
            req = New AdminCodeRequest With {.Status = AdminCodeStatus.Unavailable,
                                             .Message = Db.FriendlyMessage(ex)}
        Finally
            SetBusy(False)
            _btnResend.Enabled = True
        End Try
        If IsDisposed OrElse IsClosing Then Return

        Select Case req.Status
            Case AdminCodeStatus.Sent
                ShowCodeMode($"We sent a 6-digit code to {req.MaskedEmail}. It expires in {Passwords.ResetCodeMinutes} minutes and works once.")
                If Not first Then _notice.ShowMessage("A new code is on its way. Earlier codes no longer work.", NoticeKind.Success)
            Case AdminCodeStatus.RecentlySent
                ShowCodeMode($"Enter the 6-digit code sent to {req.MaskedEmail}.")
                _notice.ShowMessage(req.Message, NoticeKind.Info)
            Case Else
                ShowPasswordMode(req.Message)
        End Select
    End Function

    Private Sub ShowCodeMode(info As String)
        _usePassword = False
        _lblInfo.Text = info
        _lblCode.Visible = True
        _txtCode.Visible = True
        _lblPassword.Visible = False
        _txtPassword.Visible = False
        _btnResend.Text = "Send a new code"
        _btnResend.FitToText()
        Validator.ClearAll(Body)
        _txtCode.Text = ""
        _txtCode.Focus()
    End Sub

    Private Sub ShowPasswordMode(reason As String)
        _usePassword = True
        _lblInfo.Text = reason
        _lblCode.Visible = False
        _txtCode.Visible = False
        _lblPassword.Visible = True
        _txtPassword.Visible = True
        _btnResend.Text = "Try email again"
        _btnResend.FitToText()
        Validator.ClearAll(Body)
        _txtPassword.Text = ""
        _txtPassword.Focus()
    End Sub

    Private Async Sub OnResendClick(sender As Object, e As EventArgs)
        If IsBusy Then Return
        Await RequestCodeAsync(first:=False)
    End Sub

    Private Sub DigitsOnly(sender As Object, e As KeyPressEventArgs)
        If Not Char.IsControl(e.KeyChar) AndAlso Not Char.IsDigit(e.KeyChar) Then e.Handled = True
    End Sub

    Private Sub OnCodeChanged(sender As Object, e As EventArgs)
        ' Pasted text may contain spaces or dashes ("123 456"): keep the digits only.
        Dim digits = New String(_txtCode.Text.Where(AddressOf Char.IsDigit).ToArray())
        If digits <> _txtCode.Text Then
            _txtCode.Text = digits
            _txtCode.InnerTextBox.SelectionStart = digits.Length
        End If
    End Sub

    ' ---------------------------------------------------------------- confirm = save
    Protected Overrides Async Function OnSubmitAsync() As Task(Of Boolean)
        Validator.ClearAll(Body)
        _notice.HideMessage()
        Dim field As LsTextBox = If(_usePassword, _txtPassword, _txtCode)
        Dim approval As New AdminApproval()
        If _usePassword Then
            If _txtPassword.Text.Length = 0 Then Validator.SetError(_txtPassword, "Enter your password.")
            approval.Password = _txtPassword.Text
        Else
            If _txtCode.Text.Trim().Length <> 6 Then Validator.SetError(_txtCode, "Enter all 6 digits from the email.")
            approval.Code = _txtCode.Text.Trim()
        End If
        If Validator.HasErrors(Body) Then
            Shake()
            field.Focus()
            Return False
        End If

        SetBusy(True, "Saving...")
        Dim r = Await Task.Run(Function() _save(approval))
        SetBusy(False)
        Dim problem = r.Errors.FirstOrDefault(Function(x) x.Key = UserAdmin.ApprovalField)
        If problem.Value IsNot Nothing Then
            field.Text = ""
            Validator.SetError(field, problem.Value)
            Shake()
            field.Focus()
            Return False
        End If
        Result = r
        Return True
    End Function

End Class
