Friend NotInheritable Class MovementInput
    Private Sub New()
    End Sub

    Friend Shared Function RestoreForReading(hwnd As IntPtr, pid As Integer) As Boolean
        If Not KeyPresserInput.IsValidTarget(hwnd, pid) Then Return False
        Const SW_SHOWNOACTIVATE As Integer = 4
        Return Not NativeMethods.IsIconic(hwnd) OrElse NativeMethods.ShowWindowAsync(hwnd, SW_SHOWNOACTIVATE)
    End Function
End Class
