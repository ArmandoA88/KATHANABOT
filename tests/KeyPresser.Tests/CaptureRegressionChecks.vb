Imports System.Reflection
Imports System.Reflection.Emit
Imports System.Runtime.InteropServices
Imports TantraBot

' PrintWindow can ask a game to redraw. Keep it out of every compiled preview
' and polling path, and prevent runtime polling from regressing to full frames.
Friend Module CaptureRegressionChecks
    Private ReadOnly Codes As Dictionary(Of Integer, OpCode) = GetType(OpCodes).GetFields(BindingFlags.Public Or BindingFlags.Static).
        Where(Function(field) field.FieldType Is GetType(OpCode)).
        Select(Function(field) DirectCast(field.GetValue(Nothing), OpCode)).
        ToDictionary(Function(code) CInt(code.Value) And &HFFFF)

    Public Sub Run(check As Action(Of Boolean, String))
        Dim preview = GetType(TargetPixelCapture).GetMethod("TryCaptureClient", BindingFlags.Public Or BindingFlags.Static)
        Dim point = GetType(TargetPixelCapture).GetMethod("TryReadClientPixel", BindingFlags.Public Or BindingFlags.Static)
        Dim runtime = GetType(SimpleKeyPresserForm).GetMethod("CapturePixelSamples", BindingFlags.NonPublic Or BindingFlags.Static)
        check(preview IsNot Nothing AndAlso point IsNot Nothing AndAlso runtime IsNot Nothing,
              "Capture regression roots exist in the compiled app")
        If preview Is Nothing OrElse point Is Nothing OrElse runtime Is Nothing Then Return
        For Each root In {preview, point, runtime}
            Dim reachable = ReachableMethods(root)
            check(Not reachable.Any(AddressOf IsPrintWindow), $"Compiled {root.DeclaringType.Name}.{root.Name} cannot reach PrintWindow")
        Next
        Dim pollingMethods = ReachableMethods(runtime)
        check(pollingMethods.Contains(point), "Compiled runtime pixel polling uses the direct single-point reader")
        check(Not pollingMethods.Contains(preview), "Compiled runtime pixel polling does not capture complete frames")
    End Sub

    Private Function IsPrintWindow(method As MethodBase) As Boolean
        Dim import = method.GetCustomAttribute(Of DllImportAttribute)()
        Return method.Name.Equals("PrintWindow", StringComparison.OrdinalIgnoreCase) OrElse
            (import IsNot Nothing AndAlso String.Equals(import.EntryPoint, "PrintWindow", StringComparison.OrdinalIgnoreCase))
    End Function

    Private Function ReachableMethods(root As MethodBase) As HashSet(Of MethodBase)
        Dim visited As New HashSet(Of MethodBase)
        Dim pending As New Stack(Of MethodBase)
        Dim assembly = root.DeclaringType.Assembly
        pending.Push(root)
        While pending.Count > 0
            Dim method = pending.Pop()
            If Not visited.Add(method) Then Continue While
            Dim body = method.GetMethodBody()
            If body Is Nothing Then Continue While
            Dim bytes = body.GetILAsByteArray()
            Dim offset = 0
            While offset < bytes.Length
                Dim value As Integer = bytes(offset)
                offset += 1
                If value = &HFE Then
                    value = &HFE00 Or bytes(offset)
                    offset += 1
                End If
                Dim instruction = Codes(value)
                If instruction.OperandType = OperandType.InlineMethod Then
                    Dim token = BitConverter.ToInt32(bytes, offset)
                    Dim typeArguments = If(method.DeclaringType.IsGenericType, method.DeclaringType.GetGenericArguments(), Nothing)
                    Dim methodArguments = If(method.IsGenericMethod, method.GetGenericArguments(), Nothing)
                    Dim called = method.Module.ResolveMethod(token, typeArguments, methodArguments)
                    If called.DeclaringType IsNot Nothing AndAlso called.DeclaringType.Assembly Is assembly Then pending.Push(called)
                End If
                offset += OperandLength(instruction.OperandType, bytes, offset)
            End While
        End While
        Return visited
    End Function

    Private Function OperandLength(type As OperandType, bytes As Byte(), offset As Integer) As Integer
        Select Case type
            Case OperandType.InlineNone
                Return 0
            Case OperandType.ShortInlineBrTarget, OperandType.ShortInlineI, OperandType.ShortInlineVar
                Return 1
            Case OperandType.InlineVar
                Return 2
            Case OperandType.InlineI8, OperandType.InlineR
                Return 8
            Case OperandType.InlineSwitch
                Return 4 + 4 * BitConverter.ToInt32(bytes, offset)
            Case Else
                Return 4
        End Select
    End Function
End Module
