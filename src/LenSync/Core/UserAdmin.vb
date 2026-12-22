Option Strict On
Option Explicit On
Option Infer On

Imports System.Text.RegularExpressions
Imports MySql.Data.MySqlClient
Imports LenSync.Data
Imports LenSync.Models

Namespace Core

    ''' <summary>
    ''' Settings > Users and Settings > Roles &amp; access. Every method re-checks the SETTINGS permission, validates on the
    ''' server side, writes in one transaction with its audit entry, and protects the studio from locking itself out
    ''' (no deactivating yourself or the last Admin, Admin role keeps every permission). Giving an account the Admin
    ''' role (new user, role change, or reactivating a deactivated Admin) also needs the logged-in Admin's emailed code, or their password when no code
    ''' can be sent (revision item 17).
    ''' </summary>
    Public NotInheritable Class UserAdmin

        Private Sub New()
        End Sub

        Private Shared ReadOnly UsernamePattern As New Regex("^[A-Za-z0-9._-]{3,30}$")
        Private Shared ReadOnly EmailPattern As New Regex("^[^@\s]+@[^@\s]+\.[^@\s]+$")

        ' ================================================================ validation (also used by the dialogs)
        Public Shared Function UsernameProblem(username As String) As String
            username = If(username, "").Trim()
            If username.Length = 0 Then Return "Enter a username."
            If Not UsernamePattern.IsMatch(username) Then Return "3-30 letters, numbers, dots, dashes or underscores (no spaces)."
            Return Nothing
        End Function

        Public Shared Function FullNameProblem(fullName As String) As String
            fullName = If(fullName, "").Trim()
            If fullName.Length < 2 Then Return "Enter the person's full name."
            If fullName.Length > 120 Then Return "Use at most 120 characters."
            Return Nothing
        End Function

        ''' <summary>Email is optional, but needed for Forgot password.</summary>
        Public Shared Function EmailProblem(email As String) As String
            email = If(email, "").Trim()
            If email.Length = 0 Then Return Nothing
            If email.Length > 150 OrElse Not EmailPattern.IsMatch(email) Then Return "Enter a valid email address, e.g. name@gmail.com."
            Return Nothing
        End Function

        ' ================================================================ users
        Public Shared Function ListUsers() As List(Of UserSummary)
            Session.Demand(Permissions.Settings)
            Return UserRepository.ListSummaries()
        End Function

        Public Shared Function ListRoles() As List(Of Role)
            Session.Demand(Permissions.Settings)
            Return RoleRepository.ListRoles()
        End Function

        ''' <summary>Creates an active user with a temporary password (returned in Value; shown once, never stored in plain).</summary>
        ''' <remarks>For the Admin role, <paramref name="approval"/> is required (see RequestAdminCode); without it the
        ''' result's only error is on <see cref="ApprovalField"/>, after every other field passed.</remarks>
        Public Shared Function CreateUser(fullName As String, username As String, email As String, roleId As Integer,
                                          Optional approval As AdminApproval = Nothing) As AdminResult
            Session.Demand(Permissions.Settings)
            fullName = If(fullName, "").Trim()
            username = If(username, "").Trim()
            email = If(email, "").Trim()
            Dim result As New AdminResult()
            Dim p = FullNameProblem(fullName) : If p IsNot Nothing Then result.AddError("fullName", p)
            p = UsernameProblem(username)
            If p IsNot Nothing Then
                result.AddError("username", p)
            ElseIf UserRepository.UsernameExists(username) Then
                result.AddError("username", "That username is already taken.")
            End If
            p = EmailProblem(email) : If p IsNot Nothing Then result.AddError("email", p)
            Dim role = RoleRepository.ListRoles().FirstOrDefault(Function(r) r.Id = roleId)
            If role Is Nothing Then result.AddError("role", "Choose a role.")
            If Not result.Ok Then Return result
            Dim check As ApprovalCheck = Nothing
            If role.IsAdmin Then
                check = CheckApproval(approval)
                If check.Problem IsNot Nothing Then Return AdminResult.Fail(ApprovalField, check.Problem)
            End If

            Dim temp = Passwords.NewTemporaryPassword(username)
            Dim hash = Passwords.Hash(temp)
            Dim id = Db.InTransaction(Of Integer)(
                Function(conn, tx)
                    If check IsNot Nothing AndAlso Not UseApproval(conn, tx, check) Then Return 0
                    Dim newId = UserRepository.Insert(conn, tx, username, fullName, If(email.Length = 0, Nothing, email), roleId, hash)
                    AuditLog.Write(conn, tx, AuditActions.UserCreate, "users", newId, $"Created user '{username}' ({role.Name})")
                    If check IsNot Nothing Then WriteApproved(conn, tx, newId, username, check)
                    Return newId
                End Function)
            If id = 0 Then Return AdminResult.Fail(ApprovalField, CodeUsedMessage)
            Return AdminResult.Success(temp)
        End Function

        ''' <remarks>Changing the role to Admin needs <paramref name="approval"/>, as in CreateUser.</remarks>
        Public Shared Function UpdateUser(id As Integer, fullName As String, email As String, roleId As Integer,
                                          Optional approval As AdminApproval = Nothing) As AdminResult
            Session.Demand(Permissions.Settings)
            fullName = If(fullName, "").Trim()
            email = If(email, "").Trim()
            Dim existing = UserRepository.GetById(id)
            If existing Is Nothing Then Return AdminResult.Fail("", "This user no longer exists.")
            Dim roles = RoleRepository.ListRoles()
            Dim newRole = roles.FirstOrDefault(Function(r) r.Id = roleId)

            Dim result As New AdminResult()
            Dim p = FullNameProblem(fullName) : If p IsNot Nothing Then result.AddError("fullName", p)
            p = EmailProblem(email) : If p IsNot Nothing Then result.AddError("email", p)
            If newRole Is Nothing Then
                result.AddError("role", "Choose a role.")
            ElseIf roleId <> existing.RoleId Then
                If id = Session.CurrentUser.Id Then
                    result.AddError("role", "You can't change your own role.")
                ElseIf String.Equals(existing.RoleName, Role.AdminName, StringComparison.OrdinalIgnoreCase) AndAlso
                       existing.IsActive AndAlso UserRepository.CountOtherActiveAdmins(id) = 0 Then
                    result.AddError("role", "LENSYNC needs at least one active Admin.")
                End If
            End If
            If Not result.Ok Then Return result

            Dim changes As New List(Of String)
            If fullName <> existing.FullName Then changes.Add($"name '{existing.FullName}' -> '{fullName}'")
            If email <> If(existing.Email, "") Then changes.Add("email changed")
            If roleId <> existing.RoleId Then changes.Add($"role {existing.RoleName} -> {newRole.Name}")
            If changes.Count = 0 Then Return AdminResult.Success()
            Dim check As ApprovalCheck = Nothing
            If roleId <> existing.RoleId AndAlso newRole.IsAdmin Then
                check = CheckApproval(approval)
                If check.Problem IsNot Nothing Then Return AdminResult.Fail(ApprovalField, check.Problem)
            End If

            Dim saved = Db.InTransaction(Of Boolean)(
                Function(conn, tx)
                    If check IsNot Nothing AndAlso Not UseApproval(conn, tx, check) Then Return False
                    UserRepository.UpdateProfile(conn, tx, id, fullName, If(email.Length = 0, Nothing, email), roleId)
                    AuditLog.Write(conn, tx, AuditActions.UserUpdate, "users", id, $"Updated '{existing.Username}': " & String.Join("; ", changes))
                    If check IsNot Nothing Then WriteApproved(conn, tx, id, existing.Username, check)
                    Return True
                End Function)
            If Not saved Then Return AdminResult.Fail(ApprovalField, CodeUsedMessage)
            If id = Session.CurrentUser.Id Then
                Session.CurrentUser.FullName = fullName
                Session.CurrentUser.Email = If(email.Length = 0, Nothing, email)
            End If
            Return AdminResult.Success()
        End Function

        ''' <remarks>Reactivating an Admin gives Admin access back, so it needs <paramref name="approval"/>, as in CreateUser.</remarks>
        Public Shared Function SetActive(id As Integer, active As Boolean, Optional approval As AdminApproval = Nothing) As AdminResult
            Session.Demand(Permissions.Settings)
            Dim existing = UserRepository.GetById(id)
            If existing Is Nothing Then Return AdminResult.Fail("", "This user no longer exists.")
            If existing.IsActive = active Then Return AdminResult.Success()
            Dim check As ApprovalCheck = Nothing
            If active AndAlso String.Equals(existing.RoleName, Role.AdminName, StringComparison.OrdinalIgnoreCase) Then
                check = CheckApproval(approval)
                If check.Problem IsNot Nothing Then Return AdminResult.Fail(ApprovalField, check.Problem)
            End If
            If Not active Then
                If id = Session.CurrentUser.Id Then Return AdminResult.Fail("", "You can't deactivate your own account while you're logged in.")
                If String.Equals(existing.RoleName, Role.AdminName, StringComparison.OrdinalIgnoreCase) AndAlso
                   UserRepository.CountOtherActiveAdmins(id) = 0 Then
                    Return AdminResult.Fail("", "LENSYNC needs at least one active Admin. Make someone else an Admin first.")
                End If
            End If
            Dim saved = Db.InTransaction(Of Boolean)(
                Function(conn, tx)
                    If check IsNot Nothing AndAlso Not UseApproval(conn, tx, check) Then Return False
                    UserRepository.SetActive(conn, tx, id, active)
                    AuditLog.Write(conn, tx, If(active, AuditActions.UserActivate, AuditActions.UserDeactivate), "users", id,
                                   $"{If(active, "Reactivated", "Deactivated")} '{existing.Username}'")
                    If check IsNot Nothing Then WriteApproved(conn, tx, id, existing.Username, check)
                    Return True
                End Function)
            If Not saved Then Return AdminResult.Fail(ApprovalField, CodeUsedMessage)
            Return AdminResult.Success()
        End Function

        ''' <summary>Offline password reset: new temporary password (in Value), must be changed at next log-in, lock cleared.</summary>
        Public Shared Function ResetPassword(id As Integer) As AdminResult
            Session.Demand(Permissions.Settings)
            Dim existing = UserRepository.GetById(id)
            If existing Is Nothing Then Return AdminResult.Fail("", "This user no longer exists.")
            If id = Session.CurrentUser.Id Then Return AdminResult.Fail("", "To change your own password, use Change password in the sidebar.")
            If Not existing.IsActive Then Return AdminResult.Fail("", "Reactivate this account before resetting its password.")
            Dim temp = Passwords.NewTemporaryPassword(existing.Username)
            Dim hash = Passwords.Hash(temp)
            Db.InTransaction(
                Sub(conn, tx)
                    UserRepository.SetTemporaryPassword(conn, tx, id, hash)
                    AuditLog.Write(conn, tx, AuditActions.PasswordResetByAdmin, "users", id,
                                   $"Temporary password issued for '{existing.Username}'")
                End Sub)
            Return AdminResult.Success(temp)
        End Function

        ' ================================================================ admin approval (item 17)
        ''' <summary>AdminResult field key for a missing or wrong code/password.</summary>
        Public Const ApprovalField As String = "approval"
        Private Const ApprovalRequiredMessage As String = "Giving someone Admin access needs the code sent to your email."
        Private Const CodeUsedMessage As String = "This code was already used or has expired. Please send a new code."
        Private Const CodeName As String = "admin code"

        ' Password fallback state for this PC: allowed only for the Admin whose last code request could not be sent,
        ' and locked for a while after too many wrong passwords (like log-in).
        Private Shared ReadOnly _gate As New Object()
        Private Shared _passwordAllowedFor As Integer
        Private Shared _passwordStrikes As Integer
        Private Shared _passwordLockedUntil As DateTime

        Private NotInheritable Class ApprovalCheck
            Public Problem As String
            Public ResetId As Integer
            Public How As String
        End Class

        ''' <summary>True when saving this role needs an AdminApproval (new Admin, or an existing user becoming Admin).</summary>
        Public Shared Function NeedsApproval(roles As IEnumerable(Of Role), roleId As Integer, Optional currentRoleId As Integer = 0) As Boolean
            Dim r = roles.FirstOrDefault(Function(x) x.Id = roleId)
            Return r IsNot Nothing AndAlso r.IsAdmin AndAlso roleId <> currentRoleId
        End Function

        ''' <summary>
        ''' Emails a 6-digit code to the logged-in Admin (10 minutes, 5 tries, single use). If no email can be sent
        ''' (no registered email, SMTP not set, offline) the result is Unavailable and the Admin's password is accepted
        ''' instead. Blocking (sends mail): run off the UI thread.
        ''' </summary>
        Public Shared Function RequestAdminCode() As AdminCodeRequest
            Session.Demand(Permissions.Settings)
            Dim admin = UserRepository.GetById(Session.CurrentUser.Id)
            If admin Is Nothing OrElse String.IsNullOrWhiteSpace(admin.Email) Then
                Return Unavailable(admin, "Your account has no registered email, so no code can be sent.")
            End If
            If Not Mailer.IsConfigured() Then
                Return Unavailable(admin, "Email sending is not set up yet (Settings > Email), so no code can be sent.")
            End If
            Dim purpose = PasswordResetRepository.PurposeAdminGrant
            Dim masked = Mailer.MaskEmail(admin.Email)
            Dim since = PasswordResetRepository.SecondsSinceLastRequest(admin.Id, purpose)
            If since.HasValue AndAlso since.Value < Passwords.ResetResendSeconds Then
                Dim latest = PasswordResetRepository.GetLatestUnused(admin.Id, purpose)
                If latest IsNot Nothing AndAlso Not latest.IsExpired Then
                    Return New AdminCodeRequest With {
                        .Status = AdminCodeStatus.RecentlySent, .MaskedEmail = masked,
                        .Message = $"A code was sent to {masked} a moment ago. Use that one, or wait {Passwords.ResetResendSeconds - since.Value} seconds to send a new code."}
                End If
            End If

            Dim code = Passwords.NewResetCode()
            Dim resetId = PasswordResetRepository.Create(admin.Id, Passwords.HashResetCode(code), Passwords.ResetCodeMinutes, purpose)
            Try
                Auth.SendCodeEmail(admin, code, "admin approval",
                                   "Someone is giving a LENSYNC account Admin access with your login. If it wasn't you, change your password now.")
            Catch ex As Exception
                PasswordResetRepository.Discard(resetId)
                AppLog.Write(ex, "Sending admin approval code")
                Return Unavailable(admin, "The code email could not be sent (no internet, or the email settings are wrong).")
            End Try
            SyncLock _gate
                _passwordAllowedFor = 0
            End SyncLock
            AuditLog.Write(AuditActions.AdminCodeSent, "users", admin.Id, "Admin approval code emailed")
            Return New AdminCodeRequest With {.Status = AdminCodeStatus.Sent, .MaskedEmail = masked}
        End Function

        Private Shared Function Unavailable(admin As User, reason As String) As AdminCodeRequest
            SyncLock _gate
                _passwordAllowedFor = If(admin Is Nothing, 0, admin.Id)
            End SyncLock
            Return New AdminCodeRequest With {.Status = AdminCodeStatus.Unavailable, .Message = reason & " Enter your password instead."}
        End Function

        ''' <summary>Checks the code or password; does not use up the code (UseApproval does that inside the save).</summary>
        Private Shared Function CheckApproval(approval As AdminApproval) As ApprovalCheck
            Dim adminId = Session.CurrentUser.Id
            Dim code = If(approval?.Code, "").Trim()
            Dim password = If(approval?.Password, "")
            If code.Length > 0 Then
                Dim v = Auth.CheckCode(adminId, code, PasswordResetRepository.PurposeAdminGrant, AuditActions.AdminApprovalFailed, CodeName)
                If Not v.Ok Then Return New ApprovalCheck With {.Problem = v.Message.Replace("request a new", "send a new")}
                Return New ApprovalCheck With {.ResetId = v.ResetId, .How = "the code emailed to the Admin"}
            End If
            If password.Length = 0 Then Return New ApprovalCheck With {.Problem = ApprovalRequiredMessage}

            SyncLock _gate
                ' The password is a fallback only: refused while a code can be emailed.
                If _passwordAllowedFor <> adminId Then Return New ApprovalCheck With {.Problem = ApprovalRequiredMessage}
                If _passwordLockedUntil > DateTime.Now Then
                    Dim mins = Math.Max(1, CInt(Math.Ceiling((_passwordLockedUntil - DateTime.Now).TotalMinutes)))
                    Return New ApprovalCheck With {.Problem = $"Too many wrong passwords. Try again in {mins} minute{If(mins = 1, "", "s")}."}
                End If
            End SyncLock
            If Passwords.Verify(password, UserRepository.GetPasswordHash(adminId)) Then
                SyncLock _gate
                    _passwordStrikes = 0
                End SyncLock
                Return New ApprovalCheck With {.How = "the Admin's password (the code email could not be sent)"}
            End If
            Dim strikes As Integer
            SyncLock _gate
                _passwordStrikes += 1
                strikes = _passwordStrikes
                If strikes >= Passwords.MaxFailedAttempts Then
                    _passwordLockedUntil = DateTime.Now.AddMinutes(Passwords.LockMinutes)
                    _passwordStrikes = 0
                End If
            End SyncLock
            AuditLog.Write(AuditActions.AdminApprovalFailed, "users", adminId, $"Wrong password while approving an Admin (attempt {strikes})")
            Dim left = Passwords.MaxFailedAttempts - strikes
            If left <= 0 Then Return New ApprovalCheck With {.Problem = $"Too many wrong passwords. Try again in {Passwords.LockMinutes} minutes."}
            Return New ApprovalCheck With {.Problem = $"That password is not correct. {left} {If(left = 1, "try", "tries")} left."}
        End Function

        ''' <summary>Uses up the code inside the save transaction (single use). False = already used/expired: save nothing.</summary>
        Private Shared Function UseApproval(conn As MySqlConnection, tx As MySqlTransaction, check As ApprovalCheck) As Boolean
            If check.ResetId = 0 Then Return True
            Return PasswordResetRepository.MarkUsed(conn, tx, check.ResetId, Session.CurrentUser.Id, PasswordResetRepository.PurposeAdminGrant)
        End Function

        Private Shared Sub WriteApproved(conn As MySqlConnection, tx As MySqlTransaction, userId As Integer, username As String, check As ApprovalCheck)
            AuditLog.Write(conn, tx, AuditActions.AdminApproved, "users", userId, $"Admin role for '{username}' approved with {check.How}")
        End Sub

        ' ================================================================ roles & access
        Public Shared Function ListPermissions() As List(Of Permission)
            Session.Demand(Permissions.Settings)
            Return RoleRepository.ListPermissions()
        End Function

        Public Shared Function ListGrants() As HashSet(Of Tuple(Of Integer, Integer))
            Session.Demand(Permissions.Settings)
            Return RoleRepository.ListGrants()
        End Function

        ''' <summary>
        ''' Saves the permission matrix. <paramref name="grants"/> = desired (role id, permission id) pairs for the
        ''' non-Admin roles; the Admin role is never changed. People who are logged in get it within half a minute (Auth.ReadAccess).
        ''' </summary>
        Public Shared Function SaveGrants(grants As HashSet(Of Tuple(Of Integer, Integer))) As AdminResult
            Session.Demand(Permissions.Settings)
            Dim roles = RoleRepository.ListRoles()
            Dim perms = RoleRepository.ListPermissions()
            Dim current = RoleRepository.ListGrants()
            Dim summaries As New List(Of Tuple(Of Role, List(Of Integer), String))
            For Each role In roles.Where(Function(r) Not r.IsAdmin)
                Dim r = role
                Dim want = perms.Where(Function(pm) grants.Contains(Tuple.Create(r.Id, pm.Id))).Select(Function(pm) pm.Id).ToList()
                Dim had = perms.Where(Function(pm) current.Contains(Tuple.Create(r.Id, pm.Id))).Select(Function(pm) pm.Id).ToList()
                Dim added = perms.Where(Function(pm) want.Contains(pm.Id) AndAlso Not had.Contains(pm.Id)).Select(Function(pm) "+" & pm.Key)
                Dim removed = perms.Where(Function(pm) had.Contains(pm.Id) AndAlso Not want.Contains(pm.Id)).Select(Function(pm) "-" & pm.Key)
                Dim diff = String.Join(", ", added.Concat(removed))
                If diff.Length > 0 Then summaries.Add(Tuple.Create(r, want, diff))
            Next
            If summaries.Count = 0 Then Return AdminResult.Success()
            Db.InTransaction(
                Sub(conn, tx)
                    For Each s In summaries
                        RoleRepository.ReplaceGrants(conn, tx, s.Item1.Id, s.Item2)
                        AuditLog.Write(conn, tx, AuditActions.RolePermissionsUpdate, "roles", s.Item1.Id, $"{s.Item1.Name}: {s.Item3}")
                    Next
                End Sub)
            Return AdminResult.Success()
        End Function

    End Class

End Namespace
