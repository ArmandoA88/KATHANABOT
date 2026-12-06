Imports System.Text

Public Class GameWindowService
    Public Function TryGetWindowHandle(config As AppConfig) As IntPtr
        If config.Window.AllowPartialTitleMatch Then
            Return FindByPartialTitle(config.Window.ExactWindowTitle)
        End If

        Return NativeMethods.FindWindow(Nothing, config.Window.ExactWindowTitle)
    End Function

    Public Function GetClientRectOnScreen(hwnd As IntPtr) As Rectangle
        Return NativeMethods.ToClientScreenRect(hwnd)
    End Function

    Public Function IsValidHandle(hwnd As IntPtr) As Boolean
        Return hwnd <> IntPtr.Zero AndAlso NativeMethods.IsWindow(hwnd)
    End Function

    Private Function FindByPartialTitle(search As String) As IntPtr
        If String.IsNullOrWhiteSpace(search) Then
            Return IntPtr.Zero
        End If

        Dim result As IntPtr = IntPtr.Zero

        NativeMethods.EnumWindows(Function(hWnd, lParam)
                                      If Not NativeMethods.IsWindowVisible(hWnd) Then
                                          Return True
                                      End If

                                      Dim sb As New StringBuilder(512)
                                      NativeMethods.GetWindowText(hWnd, sb, sb.Capacity)
                                      Dim title As String = sb.ToString()
                                      If title.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 Then
                                          result = hWnd
                                          Return False
                                      End If

                                      Return True
                                  End Function, IntPtr.Zero)

        Return result
    End Function
End Class
