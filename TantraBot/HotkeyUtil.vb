Imports System.Globalization

Public Module HotkeyUtil
    Public Function ParseHotkey(text As String, ByRef modifiers As UInteger, ByRef key As UInteger) As Boolean
        modifiers = 0UI
        key = 0UI

        If String.IsNullOrWhiteSpace(text) Then
            Return False
        End If

        Dim tokens As String() = text.Split("+"c, StringSplitOptions.RemoveEmptyEntries)
        For Each raw As String In tokens
            Dim token As String = raw.Trim()
            If token.Equals("CTRL", StringComparison.OrdinalIgnoreCase) OrElse token.Equals("CONTROL", StringComparison.OrdinalIgnoreCase) Then
                modifiers = modifiers Or CUInt(NativeMethods.MOD_CONTROL)
            ElseIf token.Equals("ALT", StringComparison.OrdinalIgnoreCase) Then
                modifiers = modifiers Or CUInt(NativeMethods.MOD_ALT)
            ElseIf token.Equals("SHIFT", StringComparison.OrdinalIgnoreCase) Then
                modifiers = modifiers Or CUInt(NativeMethods.MOD_SHIFT)
            ElseIf token.Equals("WIN", StringComparison.OrdinalIgnoreCase) OrElse token.Equals("WINDOWS", StringComparison.OrdinalIgnoreCase) Then
                modifiers = modifiers Or CUInt(NativeMethods.MOD_WIN)
            Else
                key = VirtualKeyFromText(token)
            End If
        Next

        Return key <> 0UI
    End Function

    Public Function VirtualKeyFromText(keyText As String) As UInteger
        If String.IsNullOrWhiteSpace(keyText) Then
            Return 0UI
        End If

        Dim token As String = keyText.Trim().ToUpperInvariant()

        If token.Length = 1 Then
            Dim ch As Char = token(0)
            If ch >= "0"c AndAlso ch <= "9"c Then
                Return CUInt(AscW(ch))
            End If
            If ch >= "A"c AndAlso ch <= "Z"c Then
                Return CUInt(AscW(ch))
            End If
        End If

        If token = "SPACE" Then
            Return &H20UI
        End If

        If token = "ENTER" Then
            Return &HDUI
        End If

        If token.StartsWith("F", StringComparison.OrdinalIgnoreCase) Then
            Dim num As Integer
            If Integer.TryParse(token.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, num) Then
                If num >= 1 AndAlso num <= 24 Then
                    Return CUInt(&H70 + (num - 1))
                End If
            End If
        End If

        Return 0UI
    End Function
End Module
