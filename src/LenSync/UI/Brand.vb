Option Strict On
Option Explicit On
Option Infer On

Imports System.IO

Namespace UI

    ''' <summary>
    ''' The LENSYNC logo (shutter mark) and window icon, embedded in the exe so they travel with it.
    ''' Both are loaded once and shared: never dispose them.
    ''' </summary>
    Public NotInheritable Class Brand

        Private Const LogoResource As String = "LenSync.Assets.lensync-logo.png"
        Private Const IconResource As String = "LenSync.Assets.lensync.ico"

        Private Shared _logo As Image
        Private Shared _icon As Icon
        Private Shared _loaded As Boolean

        Private Sub New()
        End Sub

        ''' <summary>The shutter logo (256 px, transparent). Nothing if the resource is missing.</summary>
        Public Shared ReadOnly Property Logo As Image
            Get
                EnsureLoaded()
                Return _logo
            End Get
        End Property

        ''' <summary>Window / taskbar icon. Nothing if the resource is missing.</summary>
        Public Shared ReadOnly Property AppIcon As Icon
            Get
                EnsureLoaded()
                Return _icon
            End Get
        End Property

        ''' <summary>Gives <paramref name="f"/> the LENSYNC icon (keeps the default one if it cannot be loaded).</summary>
        Public Shared Sub ApplyIcon(f As Form)
            If AppIcon IsNot Nothing Then f.Icon = AppIcon
        End Sub

        Private Shared Sub EnsureLoaded()
            If _loaded Then Return
            _loaded = True
            Dim asm = GetType(Brand).Assembly
            Try
                Using s = asm.GetManifestResourceStream(LogoResource)
                    If s IsNot Nothing Then
                        Using img = Image.FromStream(s)
                            _logo = New Bitmap(img)   ' copy: Image.FromStream needs its stream for the image's lifetime
                        End Using
                    End If
                End Using
                Using s = asm.GetManifestResourceStream(IconResource)
                    If s IsNot Nothing Then _icon = New Icon(s)
                End Using
            Catch ex As Exception
                Core.AppLog.Write(ex, "Loading the LENSYNC logo")
            End Try
        End Sub

    End Class

End Namespace
