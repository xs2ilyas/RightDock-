param(
    [int[]]$Keys = @(0x11, 0x5B)
)

Add-Type -Namespace ChordNative -Name Keys -MemberDefinition @'
[DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
'@

foreach ($k in $Keys) {
    [ChordNative.Keys]::keybd_event([byte]$k, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 60
}
[array]::Reverse($Keys)
foreach ($k in $Keys) {
    [ChordNative.Keys]::keybd_event([byte]$k, 0, 2, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 40
}
Write-Output ("sent " + ($Keys -join ","))
