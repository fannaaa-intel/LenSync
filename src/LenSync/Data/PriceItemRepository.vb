Option Strict On
Option Explicit On
Option Infer On

Imports System.Data
Imports MySql.Data.MySqlClient
Imports LenSync.Core
Imports LenSync.Models

Namespace Data

    ''' <summary>
    ''' SQL for packages, and for the "used before" suggestions in Other item. Add-ons were removed (Dec 2026): the
    ''' addons table is kept for old receipts but nothing reads or writes it any more.
    ''' </summary>
    Public NotInheritable Class PriceItemRepository

        Private Sub New()
        End Sub

        Private Const SelectPackage As String = "SELECT id, name, IFNULL(inclusions, '') AS inclusions, price, is_active FROM packages"

        Public Shared Function List() As List(Of PriceItem)
            Return Db.Query(SelectPackage & " ORDER BY is_active DESC, name").Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
        End Function

        Public Shared Function GetById(id As Integer) As PriceItem
            Dim t = Db.Query(SelectPackage & " WHERE id = @id", Db.P("@id", id))
            Return If(t.Rows.Count = 0, Nothing, Map(t.Rows(0)))
        End Function

        Private Shared Function Map(r As DataRow) As PriceItem
            Return New PriceItem With {
                .Id = Db.Int(r, "id"), .Name = Db.Str(r, "name"), .Inclusions = Db.Str(r, "inclusions"),
                .Price = Convert.ToDecimal(r("price")), .IsActive = Db.Bool(r, "is_active")}
        End Function

        ''' <summary>True if another active package already uses <paramref name="name"/> (case-insensitive).</summary>
        Public Shared Function ActiveNameExists(name As String, excludeId As Integer) As Boolean
            Return Db.Scalar(Of Integer)("SELECT COUNT(*) FROM packages WHERE name = @n AND is_active = 1 AND id <> @id",
                                         Db.P("@n", name), Db.P("@id", excludeId)) > 0
        End Function

        Public Shared Function Insert(conn As MySqlConnection, tx As MySqlTransaction, item As PriceItem) As Integer
            Using cmd = Db.Command(conn, "INSERT INTO packages (name, inclusions, price) VALUES (@n, @i, @p); SELECT LAST_INSERT_ID();", tx,
                                   Db.P("@n", item.Name), Db.P("@i", item.Inclusions), Db.P("@p", item.Price))
                Return Db.ConvertValue(Of Integer)(cmd.ExecuteScalar())
            End Using
        End Function

        Public Shared Sub Update(conn As MySqlConnection, tx As MySqlTransaction, item As PriceItem)
            Using cmd = Db.Command(conn, "UPDATE packages SET name = @n, inclusions = @i, price = @p WHERE id = @id", tx,
                                   Db.P("@n", item.Name), Db.P("@i", item.Inclusions), Db.P("@p", item.Price), Db.P("@id", item.Id))
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        Public Shared Sub SetActive(conn As MySqlConnection, tx As MySqlTransaction, id As Integer, active As Boolean)
            Using cmd = Db.Command(conn, "UPDATE packages SET is_active = @a WHERE id = @id", tx,
                                   Db.P("@a", If(active, 1, 0)), Db.P("@id", id))
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>
        ''' Extras billed before on completed receipts: one entry per description (the collation makes it
        ''' case-insensitive) with the unit price of its latest line, newest first. Old Addon lines count too, so the
        ''' studio's former add-ons are still one pick away. Id = 0 (these aren't catalogue items).
        ''' </summary>
        Public Shared Function PastExtras(Optional limit As Integer = 200) As List(Of PriceItem)
            Const sql As String =
                "SELECT i.description AS name, i.unit_price AS price FROM transaction_items i " &
                "JOIN (SELECT MAX(i2.id) AS id FROM transaction_items i2 JOIN transactions t2 ON t2.id = i2.transaction_id " &
                "      WHERE t2.status = 'Completed' AND i2.item_type IN ('Other', 'Addon') GROUP BY i2.description) latest " &
                "  ON latest.id = i.id " &
                "ORDER BY i.id DESC LIMIT @limit"
            Return Db.Query(sql, Db.P("@limit", limit)).Rows.Cast(Of DataRow)().
                Select(Function(r) New PriceItem With {.Name = Db.Str(r, "name"), .Price = Convert.ToDecimal(r("price")), .IsActive = True}).
                ToList()
        End Function

    End Class

End Namespace
