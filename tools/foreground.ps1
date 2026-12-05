param(
    [string]$Process = "",
    [switch]$Click
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -Namespace FgNative -Name Win -MemberDefinition @'
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
'@

if ($Process -ne "") {
    $proc = Get-Process $Process -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
    if (-not $proc) { Write-Output "process window not found: $Process"; exit 1 }
    $h = $proc.MainWindowHandle
    $r = New-Object FgNative.Win+RECT
    [FgNative.Win]::GetWindowRect($h, [ref]$r) | Out-Null
    if ($Click) {
        $x = [int](($r.Left + $r.Right) / 2)
        $y = [int]($r.Top + 120)
        [FgNative.Win]::SetCursorPos($x, $y) | Out-Null
        Start-Sleep -Milliseconds 150
        [FgNative.Win]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
        [FgNative.Win]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
        Write-Output ("clicked " + $x + "," + $y)
        Start-Sleep -Milliseconds 300
    }
}

$h = [FgNative.Win]::GetForegroundWindow()
$pid2 = 0
[FgNative.Win]::GetWindowThreadProcessId($h, [ref]$pid2) | Out-Null
$name = ""
try { $name = (Get-Process -Id $pid2 -ErrorAction Stop).ProcessName } catch { $name = "?" }
$title = ""
try { $title = (Get-Process -Id $pid2 -ErrorAction Stop).MainWindowTitle } catch { }
Write-Output ("foreground hwnd=" + $h + " pid=" + $pid2 + " process=" + $name + " title=" + $title)
