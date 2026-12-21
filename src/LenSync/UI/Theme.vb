Option Strict On
Option Explicit On
Option Infer On

Namespace UI

    ''' <summary>
    ''' LENSYNC design tokens: navy, white and gold, the look shared by the three LenSync systems (studio SMS,
    ''' accounting, billing). Every color, font and size used by the UI lives here. Token names are roles
    ''' (Ink = the navy brand color, Charcoal = body text...), so controls don't know which palette is in use.
    ''' Gold means FOCUS: the main action, where you are, today. It is never a status and never body text on white.
    ''' Meaning never depends on color; icons, weight, text and motion carry it.
    ''' </summary>
    Public NotInheritable Class Theme

        Private Sub New()
        End Sub

        ' ---------------------------------------------------------------- palette (contrast on White in brackets)
        Public Shared ReadOnly Ink As Color = ColorTranslator.FromHtml("#102A4C")       ' navy: headings, sidebar, selected (14.4:1)
        Public Shared ReadOnly Charcoal As Color = ColorTranslator.FromHtml("#243B5E")  ' body text (11.2:1)
        Public Shared ReadOnly Slate As Color = ColorTranslator.FromHtml("#5A6B85")     ' secondary text (5.4:1)
        Public Shared ReadOnly Silver As Color = ColorTranslator.FromHtml("#97A6BB")    ' borders, disabled
        Public Shared ReadOnly Mist As Color = ColorTranslator.FromHtml("#E1E7EF")      ' dividers, card borders
        Public Shared ReadOnly Snow As Color = ColorTranslator.FromHtml("#F4F7FB")      ' page background
        Public Shared ReadOnly White As Color = Color.White                             ' cards
        ' Interaction shades (navy tints) so hover/press never needs a new hue.
        Public Shared ReadOnly SnowHover As Color = ColorTranslator.FromHtml("#EAF0F7")
        Public Shared ReadOnly MistPressed As Color = ColorTranslator.FromHtml("#D8E1EC")
        Public Shared ReadOnly RowSelected As Color = ColorTranslator.FromHtml("#E3EBF6")
        Public Shared ReadOnly Overlay As Color = ColorTranslator.FromHtml("#0A1C35")

        ' Gold accent. Gold / GoldHover / GoldPressed are fills behind navy text (7.4:1) or marks on navy;
        ' GoldDeep is for lines on white; GoldText is the only gold used for words on white (5:1).
        Public Shared ReadOnly Gold As Color = ColorTranslator.FromHtml("#E0B455")
        Public Shared ReadOnly GoldHover As Color = ColorTranslator.FromHtml("#E9C677")
        Public Shared ReadOnly GoldPressed As Color = ColorTranslator.FromHtml("#C99A3A")
        Public Shared ReadOnly GoldDeep As Color = ColorTranslator.FromHtml("#A97A1C")
        Public Shared ReadOnly GoldText As Color = ColorTranslator.FromHtml("#8A6A12")
        ''' <summary>Light gold wash (notices, the "still owed" tile) and the edge drawn around it.</summary>
        Public Shared ReadOnly GoldWash As Color = ColorTranslator.FromHtml("#FBF4E2")
        Public Shared ReadOnly GoldWashEdge As Color = ColorTranslator.FromHtml("#F0DDB0")
        ''' <summary>Soft ring around the focused input.</summary>
        Public Shared ReadOnly FocusHalo As Color = ColorTranslator.FromHtml("#F5E3B5")

        ' Navy surfaces (sidebar, sign-in panel, main tile): a gradient InkDeep -> Ink -> InkLift with frosted
        ' (translucent white) chips on it.
        Public Shared ReadOnly InkDeep As Color = ColorTranslator.FromHtml("#0A1C35")
        Public Shared ReadOnly InkLift As Color = ColorTranslator.FromHtml("#1E3F6C")
        Public Shared ReadOnly InkLine As Color = ColorTranslator.FromHtml("#2A4872")    ' dividers on navy
        Public Shared ReadOnly OnInkMuted As Color = ColorTranslator.FromHtml("#A9BCD6") ' secondary text on navy (7.4:1)
        Public Shared ReadOnly GlassOnInk As Color = Color.FromArgb(20, Color.White)
        Public Shared ReadOnly GlassBorderOnInk As Color = Color.FromArgb(44, Color.White)
        ' Window buttons drawn on navy (the sign-in screen), and the soft shadow under its white card.
        Public Shared ReadOnly GlassHoverOnInk As Color = Color.FromArgb(30, Color.White)
        Public Shared ReadOnly GlassPressedOnInk As Color = Color.FromArgb(52, Color.White)
        Public Shared ReadOnly CardShadowOnInk As Color = Color.FromArgb(6, 14, 28)
        ' Window close button: the one hue besides navy and gold (agreed with the owner 2026-12-10). It is the Windows-standard
        ' close cue; meaning still comes from the X glyph, the color only confirms it.
        Public Shared ReadOnly CloseHover As Color = ColorTranslator.FromHtml("#E81123")
        Public Shared ReadOnly ClosePressed As Color = ColorTranslator.FromHtml("#A50E1A")

        ' ---------------------------------------------------------------- typography (Segoe UI only)
        Public Const FontFamilyName As String = "Segoe UI"
        Public Const FontFamilySemibold As String = "Segoe UI Semibold"

        ' Sizes raised in Dec 2026 (revision item 18): body and labels one step up, titles/tabs/sections clearly larger.
        Public Shared ReadOnly Body As New Font(FontFamilyName, 11.0F, FontStyle.Regular)
        Public Shared ReadOnly BodyBold As New Font(FontFamilySemibold, 11.0F, FontStyle.Regular)
        Public Shared ReadOnly Label As New Font(FontFamilyName, 10.0F, FontStyle.Regular)
        Public Shared ReadOnly LabelBold As New Font(FontFamilySemibold, 10.0F, FontStyle.Regular)
        Public Shared ReadOnly Caption As New Font(FontFamilySemibold, 8.5F, FontStyle.Regular)
        Public Shared ReadOnly Hint As New Font(FontFamilyName, 9.5F, FontStyle.Regular)
        ''' <summary>Page titles (ModulePage header) and dialog headings.</summary>
        Public Shared ReadOnly TitleSmall As New Font(FontFamilySemibold, 18.0F, FontStyle.Regular)
        ''' <summary>Module title in the main window header.</summary>
        Public Shared ReadOnly Title As New Font(FontFamilySemibold, 22.0F, FontStyle.Regular)
        Public Shared ReadOnly TitleLarge As New Font(FontFamilySemibold, 24.0F, FontStyle.Regular)
        ''' <summary>Tab labels (LsTabs); the selected tab uses TabBold.</summary>
        Public Shared ReadOnly Tab As New Font(FontFamilyName, 12.0F, FontStyle.Regular)
        Public Shared ReadOnly TabBold As New Font(FontFamilySemibold, 12.0F, FontStyle.Regular)
        ''' <summary>Section headers inside a page (e.g. Dashboard card titles).</summary>
        Public Shared ReadOnly Section As New Font(FontFamilySemibold, 13.0F, FontStyle.Regular)
        Public Shared ReadOnly Button As New Font(FontFamilySemibold, 10.5F, FontStyle.Regular)
        ''' <summary>Sign-in screen headline only (the brand panel's hero text); screens and dialogs use the Title fonts.</summary>
        Public Shared ReadOnly Display As New Font(FontFamilySemibold, 26.0F, FontStyle.Regular)
        ''' <summary>Sign-in screen headline on a wide window (steps down to Display when the column is narrow).</summary>
        Public Shared ReadOnly Hero As New Font(FontFamilySemibold, 34.0F, FontStyle.Regular)
        ''' <summary>
        ''' Window-button glyphs (minimize / maximize / restore / close) from the Windows icon font: Segoe Fluent Icons
        ''' on Windows 11, Segoe MDL2 Assets on Windows 10. 7.5 pt = the 10 px glyph Windows itself uses at 100%.
        ''' </summary>
        Public Shared ReadOnly WindowGlyph As New Font(IconFontFamily(), 7.5F, FontStyle.Regular)

        Private Shared Function IconFontFamily() As String
            Using fonts As New System.Drawing.Text.InstalledFontCollection()
                For Each name In {"Segoe Fluent Icons", "Segoe MDL2 Assets"}
                    If fonts.Families.Any(Function(f) f.Name = name) Then Return name
                Next
            End Using
            Return "Segoe MDL2 Assets"
        End Function

        ''' <summary>Printed documents (receipts, reports): point sizes for paper, same single typeface.</summary>
        Public NotInheritable Class Print
            Private Sub New()
            End Sub
            ' Paper stays black and gray whatever the screen theme is: receipts and reports go to ordinary
            ' (often black-only) printers, where navy would be dithered and 6.5 pt text would turn fuzzy.
            Public Shared ReadOnly Ink As Color = ColorTranslator.FromHtml("#111111")
            Public Shared ReadOnly Slate As Color = ColorTranslator.FromHtml("#6B6B6B")
            Public Shared ReadOnly Silver As Color = ColorTranslator.FromHtml("#A3A3A3")
            Public Shared ReadOnly Mist As Color = ColorTranslator.FromHtml("#E5E5E5")
            Public Shared ReadOnly Studio As New Font(FontFamilySemibold, 12.0F, FontStyle.Regular, GraphicsUnit.Point)
            Public Shared ReadOnly DocTitle As New Font(FontFamilySemibold, 9.5F, FontStyle.Regular, GraphicsUnit.Point)
            Public Shared ReadOnly Body As New Font(FontFamilyName, 8.0F, FontStyle.Regular, GraphicsUnit.Point)
            Public Shared ReadOnly BodyBold As New Font(FontFamilySemibold, 8.0F, FontStyle.Regular, GraphicsUnit.Point)
            Public Shared ReadOnly Small As New Font(FontFamilyName, 6.5F, FontStyle.Regular, GraphicsUnit.Point)
            Public Shared ReadOnly SmallBold As New Font(FontFamilySemibold, 6.5F, FontStyle.Regular, GraphicsUnit.Point)
            Public Shared ReadOnly Total As New Font(FontFamilySemibold, 11.0F, FontStyle.Regular, GraphicsUnit.Point)
            Public Shared ReadOnly Stamp As New Font(FontFamilySemibold, 54.0F, FontStyle.Regular, GraphicsUnit.Point)
        End Class

        ' ---------------------------------------------------------------- sizes (96-dpi values; wrap with Dpi())
        Public Const RadiusSmall As Integer = 10
        Public Const Radius As Integer = 14
        Public Const ButtonHeight As Integer = 38
        Public Const ButtonMinWidth As Integer = 112
        Public Const InputHeight As Integer = 32
        Public Const Pad As Integer = 24
        Public Const Gap As Integer = 12
        Public Const UnderlineThickness As Integer = 3

        ' ---------------------------------------------------------------- motion (all < 250 ms)
        Public Const FrameMs As Integer = 15
        Public Const OpenMs As Integer = 220
        Public Const CloseMs As Integer = 160
        Public Const ShakeMs As Integer = 240
        Public Const HoverMs As Integer = 120
        Public Const OverlayOpacity As Double = 0.42
        Public Const SuccessAutoCloseMs As Integer = 2500
        Public Const ToastVisibleMs As Integer = 3200

        ' ---------------------------------------------------------------- formats
        Public Const MoneyFormat As String = "₱#,##0.00"

        ' ---------------------------------------------------------------- DPI
        Private Shared _scale As Single = 0

        ''' <summary>Screen scale factor (1.0 at 100%, 1.5 at 150%). The app is system-DPI aware.</summary>
        Public Shared ReadOnly Property DpiScale As Single
            Get
                If _scale <= 0 Then
                    Using g = Graphics.FromHwnd(IntPtr.Zero)
                        _scale = g.DpiX / 96.0F
                    End Using
                End If
                Return _scale
            End Get
        End Property

        ''' <summary>Converts a 96-dpi pixel value to device pixels. Use for every size set in code.</summary>
        Public Shared Function Dpi(value As Integer) As Integer
            Return CInt(Math.Round(value * DpiScale))
        End Function

        Public Shared Function Dpi(value As Single) As Single
            Return value * DpiScale
        End Function

        Public Shared Function Dpi(width As Integer, height As Integer) As Size
            Return New Size(Dpi(width), Dpi(height))
        End Function

        ''' <summary>Linear blend between two theme colors (used by hover/press transitions).</summary>
        Public Shared Function Blend(fromColor As Color, toColor As Color, t As Double) As Color
            t = Math.Max(0, Math.Min(1, t))
            Return Color.FromArgb(
                CInt(fromColor.A + (CInt(toColor.A) - fromColor.A) * t),
                CInt(fromColor.R + (CInt(toColor.R) - fromColor.R) * t),
                CInt(fromColor.G + (CInt(toColor.G) - fromColor.G) * t),
                CInt(fromColor.B + (CInt(toColor.B) - fromColor.B) * t))
        End Function

    End Class

End Namespace
