Option Strict On
Option Explicit On
Option Infer On

Imports LenSync.Data
Imports LenSync.Models

Namespace Core

    ''' <summary>
    ''' Settings > Packages (create, edit, deactivate/reactivate; never delete). Add-ons were removed in Dec 2026:
    ''' extras are billed as Other items. The old ADDON_* audit entries stay readable.
    ''' </summary>
    Public NotInheritable Class PricingAdmin

        Private Sub New()
        End Sub

        Public Const MaxInclusions As Integer = 1000

        Public Shared Function NameProblem(name As String) As String
            name = If(name, "").Trim()
            If name.Length < 2 Then Return "Enter a name."
            If name.Length > 100 Then Return "Use at most 100 characters."
            Return Nothing
        End Function

        Public Shared Function PriceProblem(price As Decimal) As String
            If price <= 0D Then Return "The price must be more than ₱0.00."
            If price > Money.MaxAmount Then Return $"The price can't be more than {Money.Format(Money.MaxAmount)}."
            Return Nothing
        End Function

        Public Shared Function List() As List(Of PriceItem)
            Session.Demand(Permissions.Settings)
            Return PriceItemRepository.List()
        End Function

        ''' <summary>Creates (Id = 0) or updates a package. Value = the package's id.</summary>
        Public Shared Function Save(item As PriceItem) As AdminResult
            Session.Demand(Permissions.Settings)
            item.Name = If(item.Name, "").Trim()
            item.Inclusions = If(item.Inclusions, "").Trim()
            Dim result As New AdminResult()
            Dim p = NameProblem(item.Name)
            If p IsNot Nothing Then
                result.AddError("name", p)
            ElseIf PriceItemRepository.ActiveNameExists(item.Name, item.Id) Then
                result.AddError("name", "An active package already has this name.")
            End If
            If item.Inclusions.Length > MaxInclusions Then result.AddError("inclusions", $"Use at most {MaxInclusions} characters.")
            p = PriceProblem(item.Price) : If p IsNot Nothing Then result.AddError("price", p)
            If Not result.Ok Then Return result

            If item.Id = 0 Then
                Dim newId = Db.InTransaction(Of Integer)(
                    Function(conn, tx)
                        Dim id = PriceItemRepository.Insert(conn, tx, item)
                        AuditLog.Write(conn, tx, AuditActions.PackageCreate, "packages", id,
                                       $"Added package '{item.Name}' at {Money.Format(item.Price)}")
                        Return id
                    End Function)
                Return AdminResult.Success(newId)
            End If

            Dim existing = PriceItemRepository.GetById(item.Id)
            If existing Is Nothing Then Return AdminResult.Fail("", "This package no longer exists.")
            Dim changes As New List(Of String)
            If existing.Name <> item.Name Then changes.Add($"name '{existing.Name}' -> '{item.Name}'")
            If existing.Price <> item.Price Then changes.Add($"price {Money.Format(existing.Price)} -> {Money.Format(item.Price)}")
            If existing.Inclusions <> item.Inclusions Then changes.Add("inclusions changed")
            If changes.Count = 0 Then Return AdminResult.Success(item.Id)
            Db.InTransaction(
                Sub(conn, tx)
                    PriceItemRepository.Update(conn, tx, item)
                    AuditLog.Write(conn, tx, AuditActions.PackageUpdate, "packages", item.Id,
                                   $"Updated package '{existing.Name}': " & String.Join("; ", changes))
                End Sub)
            Return AdminResult.Success(item.Id)
        End Function

        Public Shared Function SetActive(id As Integer, active As Boolean) As AdminResult
            Session.Demand(Permissions.Settings)
            Dim existing = PriceItemRepository.GetById(id)
            If existing Is Nothing Then Return AdminResult.Fail("", "This package no longer exists.")
            If existing.IsActive = active Then Return AdminResult.Success()
            If active AndAlso PriceItemRepository.ActiveNameExists(existing.Name, id) Then
                Return AdminResult.Fail("", $"Another active package is named '{existing.Name}'. Rename one of them first.")
            End If
            Dim action = If(active, AuditActions.PackageActivate, AuditActions.PackageDeactivate)
            Db.InTransaction(
                Sub(conn, tx)
                    PriceItemRepository.SetActive(conn, tx, id, active)
                    AuditLog.Write(conn, tx, action, "packages", id, $"{If(active, "Reactivated", "Deactivated")} package '{existing.Name}'")
                End Sub)
            Return AdminResult.Success()
        End Function

    End Class

End Namespace
