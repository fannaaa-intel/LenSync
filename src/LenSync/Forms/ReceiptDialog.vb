Option Strict On
Option Explicit On
Option Infer On

Imports System.Threading.Tasks
Imports LenSync.Core
Imports LenSync.Models
Imports LenSync.Printing
Imports LenSync.UI
Imports LenSync.UI.Dialogs

''' <summary>
''' Shows the acknowledgment receipt exactly as it will print (5.5" wide, as tall as its content), right after a
''' payment or when opened from Sales. "Print receipt" lets the user pick the printer; each printed copy is counted
''' and audited.
''' </summary>
Public Class ReceiptDialog
    Inherits LsFormDialog

    Private ReadOnly _receipt As Receipt
    Private ReadOnly _pageH As Single
    Private _preview As Bitmap
    Private _previewWidth As Integer

    Public Sub New(receipt As Receipt, afterSale As Boolean, changeAmount As Decimal)
        MyBase.New(If(afterSale, "Payment saved", "Receipt"),
                   HeadingFor(receipt, afterSale, changeAmount),
                   SubtitleFor(receipt, afterSale),
                   If(receipt.PrintedCount > 0, "Reprint receipt", "Print receipt"), If(afterSale, "Done", "Close"),
                   PreviewSize(receipt).Width, PreviewSize(receipt).Height)
        _receipt = receipt
        _pageH = PageHeight(receipt)
        If afterSale Then StrongFrame = True
        AddHandler Body.Paint, AddressOf PaintPreview
    End Sub

    Private Shared Function HeadingFor(r As Receipt, afterSale As Boolean, change As Decimal) As String
        If Not afterSale Then Return r.ReceiptNo
        If r.PaymentMethod = PaymentMethods.Cash AndAlso change > 0D Then Return "Give change: " & Money.Format(change)
        Return "Payment complete"
    End Function

    Private Shared Function SubtitleFor(r As Receipt, afterSale As Boolean) As String
        If afterSale Then Return $"{r.ReceiptNo} is saved for {r.CustomerName}. Print the receipt for the customer."
        Dim printed = If(r.PrintedCount > 0, $"printed {r.PrintedCount}×", "not printed yet")
        Return $"{r.CustomerName}  ·  {Money.Format(r.Total)}  ·  {If(r.IsVoided, "VOIDED", "Completed")}  ·  {printed}"
    End Function

    ''' <summary>The receipt's page height in points (falls back to half letter if it can't be measured).</summary>
    Private Shared Function PageHeight(r As Receipt) As Single
        Try
            Return InvoicePrinter.PageHeightFor(r)
        Catch ex As Exception
            AppLog.Write(ex, "Measuring receipt")
            Return InvoicePrinter.MaxPageHeightPt
        End Try
    End Function

    ''' <summary>Preview size (96-dpi) that fits the screen: receipt-shaped, as large as the screen allows.</summary>
    Private Shared Function PreviewSize(r As Receipt) As Size
        Dim availH = Screen.FromPoint(Cursor.Position).WorkingArea.Height / Theme.DpiScale
        Dim maxH = Math.Max(300, Math.Min(640, availH - 260))
        ' As large as the screen allows: limited by height for long receipts and by a readable card width
        ' (480 px) for short ones, so a compact receipt is shown bigger instead of shrunk like a full page.
        Dim scale = Math.Min(maxH / PageHeight(r), 480.0 / InvoicePrinter.PageWidthPt)
        Dim h = CInt(Math.Ceiling(PageHeight(r) * scale))
        Dim w = CInt(Math.Ceiling(InvoicePrinter.PageWidthPt * scale))
        Return New Size(Math.Max(w, 400), h + 2)
    End Function

    Private Sub PaintPreview(sender As Object, e As PaintEventArgs)
        Dim g = e.Graphics
        Dim h = Body.Height - 2
        Dim w = CInt(h * InvoicePrinter.PageWidthPt / _pageH)
        If _preview Is Nothing OrElse _previewWidth <> w Then
            _preview?.Dispose()
            Try
                _preview = InvoicePrinter.RenderPreview(_receipt, w)
                _previewWidth = w   ' the width asked for: the picture itself never gets narrower than its minimum
            Catch ex As Exception
                AppLog.Write(ex, "Rendering receipt preview")
                TextRenderer.DrawText(g, "The preview couldn't be drawn. You can still print the receipt.", Theme.Body, Body.ClientRectangle, Theme.Slate,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.WordBreak)
                Return
            End Try
        End If
        Dim x = (Body.Width - _preview.Width) \ 2
        ' Explicit pixel size: the bitmap carries a paper DPI, which DrawImageUnscaled would honour (and enlarge).
        g.DrawImage(_preview, New Rectangle(x, 1, _preview.Width, _preview.Height))
        Using p As New Pen(Theme.Mist)
            g.DrawRectangle(p, x - 1, 0, _preview.Width + 1, _preview.Height + 1)
        End Using
    End Sub

    Protected Overrides Async Function OnSubmitAsync() As Task(Of Boolean)
        Dim printer As String
        Try
            printer = InvoicePrinter.Print(Me, _receipt)
        Catch ex As Exception
            AppLog.Write(ex, "Printing receipt " & _receipt.ReceiptNo)
            LsDialog.Error("The receipt couldn't be printed. Check that the printer is on and connected, then try again.", "Printing failed")
            Return False
        End Try
        If printer Is Nothing Then Return False
        SetBusy(True, "Saving...")
        Dim id = _receipt.TransactionId
        Try
            Await Task.Run(Function() Billing.RecordPrint(id, printer))
        Catch ex As Exception
            ' The paper is already out: say so, or the cashier prints it a second time.
            AppLog.Write(ex, "Recording the print of " & _receipt.ReceiptNo)
            SetBusy(False)
            LsDialog.Warning($"Receipt {_receipt.ReceiptNo} was sent to {printer}, but the print couldn't be recorded in the audit log. There's no need to print it again.",
                             "Printed, not recorded")
            Return True
        End Try
        SetBusy(False)
        Toast.Show($"Receipt {_receipt.ReceiptNo} sent to {printer}.", ToastKind.Success)
        Return True
    End Function

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _preview?.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
