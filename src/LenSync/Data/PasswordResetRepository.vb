Option Strict On
Option Explicit On
Option Infer On

Imports MySql.Data.MySqlClient
Imports LenSync.Core
Imports LenSync.Models

Namespace Data

    ''' <summary>
    ''' SQL for password_resets (emailed 6-digit codes, stored hashed). <c>purpose</c> keeps the two kinds apart:
    ''' a forgot-password code never approves an Admin, and asking for one never retires the other.
    ''' </summary>
    Public NotInheritable Class PasswordResetRepository

        Public Const PurposePasswordReset As String = "PasswordReset"
        ''' <summary>Code emailed to the logged-in Admin before another account gets the Admin role.</summary>
        Public Const PurposeAdminGrant As String = "AdminGrant"

        Private Sub New()
        End Sub

        ''' <summary>Seconds since this user's last code that was really sent (see <see cref="Discard"/>), or Nothing.</summary>
        Public Shared Function SecondsSinceLastRequest(userId As Integer, Optional purpose As String = PurposePasswordReset) As Integer?
            Dim t = Db.Query("SELECT TIMESTAMPDIFF(SECOND, MAX(created_at), NOW()) AS secs FROM password_resets " &
                             "WHERE user_id = @u AND purpose = @p AND expires_at > created_at", Db.P("@u", userId), Db.P("@p", purpose))
            Dim v = t.Rows(0)("secs")
            If TypeOf v Is DBNull Then Return Nothing
            Return Convert.ToInt32(v)
        End Function

        ''' <summary>Stores a new code (hash only) and retires any older unused code for the user.</summary>
        Public Shared Function Create(userId As Integer, codeHash As String, validMinutes As Integer,
                                      Optional purpose As String = PurposePasswordReset) As Integer
            Return Db.InTransaction(Of Integer)(
                Function(conn, tx)
                    Using retire = Db.Command(conn,
                        "UPDATE password_resets SET used_at = NOW() WHERE user_id = @u AND purpose = @p AND used_at IS NULL",
                        tx, Db.P("@u", userId), Db.P("@p", purpose))
                        retire.ExecuteNonQuery()
                    End Using
                    Using insert = Db.Command(conn,
                        "INSERT INTO password_resets (user_id, purpose, code_hash, expires_at) " &
                        "VALUES (@u, @p, @h, DATE_ADD(NOW(), INTERVAL @m MINUTE)); SELECT LAST_INSERT_ID();",
                        tx, Db.P("@u", userId), Db.P("@p", purpose), Db.P("@h", codeHash), Db.P("@m", validMinutes))
                        Return Db.ConvertValue(Of Integer)(insert.ExecuteScalar())
                    End Using
                End Function)
        End Function

        ''' <summary>
        ''' The code's email could not be sent: the code can't be used and doesn't count for the "please wait" limit
        ''' (expires_at = created_at marks it), so the user can try again at once.
        ''' </summary>
        Public Shared Sub Discard(resetId As Integer)
            Db.Execute("UPDATE password_resets SET used_at = NOW(), expires_at = created_at WHERE id = @id AND used_at IS NULL", Db.P("@id", resetId))
        End Sub

        ''' <summary>The user's newest unused code, or Nothing.</summary>
        Public Shared Function GetLatestUnused(userId As Integer, Optional purpose As String = PurposePasswordReset) As PasswordReset
            Dim t = Db.Query(
                "SELECT id, user_id, code_hash, attempts, (expires_at <= NOW()) AS is_expired FROM password_resets " &
                "WHERE user_id = @u AND purpose = @p AND used_at IS NULL ORDER BY id DESC LIMIT 1",
                Db.P("@u", userId), Db.P("@p", purpose))
            If t.Rows.Count = 0 Then Return Nothing
            Dim r = t.Rows(0)
            Return New PasswordReset With {
                .Id = Db.Int(r, "id"), .UserId = Db.Int(r, "user_id"), .CodeHash = Db.Str(r, "code_hash"),
                .Attempts = Db.Int(r, "attempts"), .IsExpired = Db.Bool(r, "is_expired")}
        End Function

        ''' <summary>Counts a wrong code; the code dies at the attempt limit. Returns the new attempt count.</summary>
        Public Shared Function RegisterWrongCode(resetId As Integer) As Integer
            Return Db.Scalar(Of Integer)(
                "UPDATE password_resets SET used_at = IF(attempts + 1 >= @max, NOW(), used_at), attempts = attempts + 1 WHERE id = @id; " &
                "SELECT attempts FROM password_resets WHERE id = @id;",
                Db.P("@id", resetId), Db.P("@max", Passwords.ResetMaxAttempts))
        End Function

        ''' <summary>
        ''' Uses up a code inside the caller's transaction. False if it was already used, retired or expired, or belongs
        ''' to another user or purpose.
        ''' </summary>
        Public Shared Function MarkUsed(conn As MySqlConnection, tx As MySqlTransaction, resetId As Integer, userId As Integer,
                                        Optional purpose As String = PurposePasswordReset) As Boolean
            Using cmd = Db.Command(conn,
                "UPDATE password_resets SET used_at = NOW() " &
                "WHERE id = @id AND user_id = @u AND purpose = @p AND used_at IS NULL AND expires_at > NOW()",
                tx, Db.P("@id", resetId), Db.P("@u", userId), Db.P("@p", purpose))
                Return cmd.ExecuteNonQuery() = 1
            End Using
        End Function

    End Class

End Namespace
