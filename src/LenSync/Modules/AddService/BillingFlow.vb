Option Strict On
Option Explicit On
Option Infer On

Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.Models
Imports LenSync.UI.Dialogs

Namespace Modules.AddService

    ''' <summary>
    ''' Bill one booking: open the bill, and after the payment is saved show the receipt to print.
    ''' Shared by the Bookings ("Bill now") and Billing ("Bill this booking", "Walk-in bill") tabs.
    ''' </summary>
    Friend NotInheritable Class BillingFlow

        Private Sub New()
        End Sub

        ''' <summary>Returns True if a payment was saved (False if cancelled or the bill was voided).</summary>
        Public Shared Async Function RunAsync(owner As Control, bookingId As Integer) As Task(Of Boolean)
            Dim start As BillStart
            owner.UseWaitCursor = True
            Try
                start = Await Task.Run(Function() Billing.StartBill(bookingId))
            Catch ex As Exception
                AppLog.Write(ex, "Opening a bill")
                LsDialog.Error(Db.FriendlyMessage(ex))
                Return False
            Finally
                owner.UseWaitCursor = False
            End Try
            Dim booking = start.Booking
            If booking Is Nothing Then
                LsDialog.Warning("This booking no longer exists. The list will refresh.", "Can't bill")
                Return False
            End If
            If booking.Status <> BookingStatus.Approved Then
                LsDialog.Warning($"{booking.BookingNo} is {booking.DisplayStatus.ToLowerInvariant()}. Only approved bookings that aren't fully paid can be billed.", "Can't bill")
                Return False
            End If

            Dim outcome As SaleOutcome
            Using dlg As New BillingDialog(start)
                If dlg.ShowCard() <> DialogResult.OK Then
                    If dlg.WasVoided Then
                        AppEvents.RaiseSalesChanged()
                        Toast.Show($"The bill for {booking.BookingNo} was voided. No receipt was issued.", ToastKind.Success)
                    End If
                    Return False
                End If
                outcome = dlg.Outcome
            End Using
            AppEvents.RaiseSalesChanged()

            Dim receipt As Receipt = Nothing
            Try
                receipt = Await Task.Run(Function() Billing.LoadReceipt(outcome.TransactionId))
            Catch ex As Exception
                AppLog.Write(ex, "Loading receipt after sale")
            End Try
            If receipt Is Nothing Then
                Toast.Show($"Payment saved as {outcome.ReceiptNo}. Open it from Sales to print the receipt.", ToastKind.Warning)
                Return True
            End If
            Using dlg As New ReceiptDialog(receipt, afterSale:=True, changeAmount:=outcome.ChangeAmount)
                dlg.ShowCard()
            End Using
            Return True
        End Function

    End Class

End Namespace
