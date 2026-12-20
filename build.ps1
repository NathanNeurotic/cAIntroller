param([string]$Out = "$PSScriptRoot\caintroller.exe")
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:WINDIR\System32\WinMetadata"
& "$fw\csc.exe" /nologo /platform:x64 "/out:$Out" `
  "/r:$md\Windows.Foundation.winmd" "/r:$md\Windows.Devices.winmd" `
  "/r:$fw\System.Runtime.dll" "/r:$fw\System.Runtime.WindowsRuntime.dll" `
  "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll" `
  "/r:$fw\System.Threading.Tasks.dll" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll `
  "$PSScriptRoot\caintroller.cs"
exit $LASTEXITCODE
