Option Strict On
Option Explicit On
Option Infer On

Namespace Models

    ''' <summary>
    ''' bookings.status values. LENSYNC is billing-only: the booking system owns Pending (never shown here) and approves
    ''' bookings; Approved (ready to bill) -> Paid, or Approved -> Voided (bill voided in Billing, reason required).
    ''' Cancelled is kept readable for bookings cancelled before Dec 2026.
    ''' </summary>
    Public NotInheritable Class BookingStatus
        Private Sub New()
        End Sub
        Public Const Pending As String = "Pending"
        Public Const Approved As String = "Approved"
        Public Const Paid As String = "Paid"
        Public Const Cancelled As String = "Cancelled"
        Public Const Voided As String = "Voided"

        ' Display words (derived from status + downpayment; never stored).
        Public Const NeedsDownpayment As String = "Needs downpayment"
        Public Const Downpaid As String = "Downpaid"
        Public Const FullyPaid As String = "Fully paid"
    End Class

    ''' <summary>bookings.source values.</summary>
    Public NotInheritable Class BookingSources
        Private Sub New()
        End Sub
        Public Const BookingSystem As String = "Booking system"
        Public Const WalkIn As String = "Walk-in"
    End Class

    ''' <summary>
    ''' Stored values: Cash, GCash, Maya (unchanged in the DB). On screen the choice is Cash | E-Payment, and E-Payment
    ''' then asks for the provider (GCash / Maya) and a reference number (no API integration).
    ''' </summary>
    Public NotInheritable Class PaymentMethods
        Private Sub New()
        End Sub
        Public Const Cash As String = "Cash"
        Public Const GCash As String = "GCash"
        Public Const Maya As String = "Maya"
        Public Shared ReadOnly All As String() = {Cash, GCash, Maya}
        ''' <summary>Display name of the e-wallet group (never stored).</summary>
        Public Const EPayment As String = "E-Payment"
        ''' <summary>The method choice shown on screen.</summary>
        Public Shared ReadOnly Choices As String() = {Cash, EPayment}
        ''' <summary>E-Payment providers (stored values).</summary>
        Public Shared ReadOnly Providers As String() = {GCash, Maya}

        Public Shared Function IsEWallet(method As String) As Boolean
            Return method = GCash OrElse method = Maya
        End Function

        ''' <summary>"Cash" or "E-Payment (GCash)"; other/old values are shown as stored.</summary>
        Public Shared Function Label(method As String) As String
            Return If(IsEWallet(method), $"{EPayment} ({method})", If(method, ""))
        End Function

        ''' <summary>"Cash", "E-Payment (GCash) · Ref 1234", or "—" when there is no method.</summary>
        Public Shared Function Describe(method As String, reference As String) As String
            If String.IsNullOrEmpty(method) Then Return "—"
            Return Label(method) & If(String.IsNullOrEmpty(reference), "", " · Ref " & reference)
        End Function
    End Class

    ''' <summary>transaction_items.item_type values.</summary>
    Public NotInheritable Class ItemTypes
        Private Sub New()
        End Sub
        Public Const Package As String = "Package"
        ''' <summary>Old receipts only: add-ons were removed in Dec 2026 (extras are Other lines now).</summary>
        Public Const Addon As String = "Addon"
        Public Const Other As String = "Other"
    End Class

    ''' <summary>transactions.discount_type values.</summary>
    Public NotInheritable Class DiscountTypes
        Private Sub New()
        End Sub
        Public Const Fixed As String = "Fixed"
        Public Const Percent As String = "Percent"
    End Class

    Public Enum BookingFilter
        ''' <summary>Approved: needs downpayment or downpaid (still to bill).</summary>
        Open
        ''' <summary>Fully paid.</summary>
        Paid
        Voided
        Cancelled
        ''' <summary>Everything LENSYNC shows (Pending bookings belong to the booking system and are never listed).</summary>
        All
    End Enum

    Public Class Booking
        Public Property Id As Integer
        Public Property BookingNo As String = ""
        Public Property CustomerName As String = ""
        Public Property ContactNo As String = ""
        Public Property CustomerEmail As String = ""
        Public Property PackageId As Integer?
        Public Property PackageName As String = ""
        Public Property PackagePrice As Decimal
        Public Property ScheduleAt As DateTime
        Public Property Downpayment As Decimal
        ''' <summary>Cash / GCash / Maya, or "" when there is no downpayment.</summary>
        Public Property DownpaymentMethod As String = ""
        Public Property DownpaymentRef As String = ""
        ''' <summary>When the downpayment was recorded (Nothing when there is none).</summary>
        Public Property DownpaymentAt As DateTime?
        Public Property Status As String = BookingStatus.Approved
        ''' <summary>Booking system or Walk-in.</summary>
        Public Property Source As String = BookingSources.BookingSystem
        Public Property Notes As String = ""
        ''' <summary>Why a Cancelled/Voided booking was closed ("" otherwise).</summary>
        Public Property ClosedReason As String = ""
        Public Property ClosedAt As DateTime?
        ''' <summary>When the booking reached LENSYNC (created_at).</summary>
        Public Property CreatedAt As DateTime

        ''' <summary>Approved = can be billed (and take a downpayment if it has none).</summary>
        Public ReadOnly Property IsOpen As Boolean
            Get
                Return Status = BookingStatus.Approved
            End Get
        End Property

        Public ReadOnly Property CanTakeDownpayment As Boolean
            Get
                Return IsOpen AndAlso Downpayment = 0D
            End Get
        End Property

        ''' <summary>Payment-based status for the screen: Needs downpayment / Downpaid / Fully paid / Voided / Cancelled.</summary>
        Public ReadOnly Property DisplayStatus As String
            Get
                Select Case Status
                    Case BookingStatus.Approved : Return If(Downpayment > 0D, BookingStatus.Downpaid, BookingStatus.NeedsDownpayment)
                    Case BookingStatus.Paid : Return BookingStatus.FullyPaid
                    Case Else : Return Status
                End Select
            End Get
        End Property
    End Class

    ''' <summary>One step of a booking's status history (read-only timeline).</summary>
    Public Class HistoryStep
        Public Property At As DateTime?
        Public Property Title As String = ""
        Public Property Detail As String = ""
        ''' <summary>Staff name ("" when unknown).</summary>
        Public Property By As String = ""
    End Class

    ''' <summary>What Record downpayment submits.</summary>
    Public Class DownpaymentRequest
        Public Property BookingId As Integer
        Public Property Amount As Decimal
        Public Property Method As String = ""
        Public Property ReferenceNo As String = ""
        ''' <summary>The user was told this reference is already recorded elsewhere and chose to go on (audited).</summary>
        Public Property AllowReusedReference As Boolean
    End Class

    ''' <summary>One line on a bill (and on transaction_items once saved).</summary>
    Public Class BillLine
        Public Property ItemType As String = ItemTypes.Other
        ''' <summary>packages.id (addons.id on old Addon lines); Nothing for Other.</summary>
        Public Property RefId As Integer?
        Public Property Description As String = ""
        Public Property Qty As Integer = 1
        Public Property UnitPrice As Decimal
        ''' <summary>Package lines on a receipt: the package's inclusions (display only, never saved with the line).</summary>
        Public Property Inclusions As String = ""

        Public ReadOnly Property LineTotal As Decimal
            Get
                Return Qty * UnitPrice
            End Get
        End Property

        Public Function Clone() As BillLine
            Return DirectCast(MemberwiseClone(), BillLine)
        End Function
    End Class

    ''' <summary>A discount: Fixed (peso amount) or Percent of the subtotal. A reason is always required.</summary>
    Public Class Discount
        Public Property Kind As String = DiscountTypes.Fixed
        Public Property Value As Decimal
        Public Property Reason As String = ""
    End Class

    Public Class BillTotals
        Public Property Subtotal As Decimal
        Public Property DiscountAmount As Decimal
        ''' <summary>Percent (e.g. 6 = 6%), from Settings > Studio at the time of billing.</summary>
        Public Property TaxRate As Decimal
        Public Property TaxAmount As Decimal
        ''' <summary>Subtotal - discount + tax.</summary>
        Public Property Total As Decimal
        Public Property Downpayment As Decimal
        Public Property BalanceDue As Decimal
    End Class

    ''' <summary>What the cashier submits when completing a payment.</summary>
    Public Class SaleRequest
        Public Property BookingId As Integer
        Public Property Lines As New List(Of BillLine)
        ''' <summary>Nothing = no discount.</summary>
        Public Property Discount As Discount
        Public Property PaymentMethod As String = PaymentMethods.Cash
        Public Property ReferenceNo As String = ""
        ''' <summary>The cashier was told this reference is already recorded elsewhere and chose to go on (audited).</summary>
        Public Property AllowReusedReference As Boolean
        Public Property AmountTendered As Decimal
        ''' <summary>The balance the cashier saw; the save stops if prices changed meanwhile.</summary>
        Public Property ExpectedBalance As Decimal
    End Class

    Public Class SaleOutcome
        Public Property TransactionId As Integer
        Public Property ReceiptNo As String = ""
        Public Property ChangeAmount As Decimal
    End Class

    ''' <summary>What the bill opens with: the booking (still Approved), the extras billed before and the tax rate.</summary>
    Public Class BillStart
        Public Property Booking As Booking
        ''' <summary>Other item suggestions: past extras (Name = description, Price = last price), newest first.</summary>
        Public Property PastExtras As New List(Of PriceItem)
        Public Property TaxRate As Decimal
    End Class

    Public Enum SalesRange
        Today
        Last7Days
        Last30Days
        All
    End Enum

    ''' <summary>A row in Add Service > Sales.</summary>
    Public Class SaleSummary
        Public Property Id As Integer
        Public Property ReceiptNo As String = ""
        Public Property CreatedAt As DateTime
        Public Property CustomerName As String = ""
        Public Property BookingNo As String = ""
        Public Property PaymentMethod As String = ""
        ''' <summary>GCash/Maya reference ("" for cash).</summary>
        Public Property ReferenceNo As String = ""
        Public Property Total As Decimal
        Public Property BalanceDue As Decimal
        Public Property CashierName As String = ""
        Public Property Status As String = ""
    End Class

    ''' <summary>Everything printed on the acknowledgment receipt.</summary>
    Public Class Receipt
        Public Property TransactionId As Integer
        Public Property ReceiptNo As String = ""
        Public Property CreatedAt As DateTime
        Public Property BookingNo As String = ""
        Public Property CustomerName As String = ""
        Public Property ContactNo As String = ""
        Public Property ScheduleAt As DateTime
        Public Property Lines As New List(Of BillLine)
        Public Property Subtotal As Decimal
        Public Property DiscountType As String = ""
        Public Property DiscountValue As Decimal
        Public Property DiscountAmount As Decimal
        Public Property DiscountReason As String = ""
        Public Property TaxRate As Decimal
        Public Property TaxAmount As Decimal
        Public Property Total As Decimal
        Public Property Downpayment As Decimal
        Public Property DownpaymentMethod As String = ""
        Public Property DownpaymentRef As String = ""
        Public Property DownpaymentAt As DateTime?
        Public Property BalanceDue As Decimal
        Public Property PaymentMethod As String = ""
        Public Property ReferenceNo As String = ""
        Public Property AmountTendered As Decimal
        Public Property ChangeAmount As Decimal
        Public Property CashierName As String = ""
        Public Property Status As String = ""
        Public Property VoidReason As String = ""
        Public Property VoidedAt As DateTime?
        Public Property PrintedCount As Integer
        ' Studio details (from settings) at the time the receipt is shown/printed.
        Public Property BusinessName As String = ""
        Public Property Address As String = ""
        Public Property Contact As String = ""
        Public Property LogoPath As String = ""

        Public ReadOnly Property IsVoided As Boolean
            Get
                Return Status = "Voided"
            End Get
        End Property
    End Class

End Namespace
