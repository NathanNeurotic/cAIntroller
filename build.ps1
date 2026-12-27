# Builds caintroller.exe (and cAIntroller-gui.exe when present) with the C# compiler included with Windows.
param([string]$Out = "$PSScriptRoot\caintroller.exe", [string]$Version = "local build")
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:WINDIR\System32\WinMetadata"
$info = Join-Path ([IO.Path]::GetTempPath()) "caintroller-version-$PID.cs"
$ico = Join-Path $PSScriptRoot "assets\caintroller.ico"
Set-Content $info "[assembly: System.Reflection.AssemblyTitle(`"cAIntroller`")][assembly: System.Reflection.AssemblyInformationalVersion(`"$Version`")]"
try {
    $cscArgs = @(
        "/nologo",
        "/platform:x64",
        "/out:$Out",
        "/r:$md\Windows.Foundation.winmd",
        "/r:$md\Windows.Devices.winmd",
        "/r:$fw\System.Runtime.dll",
        "/r:$fw\System.Runtime.WindowsRuntime.dll",
        "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll",
        "/r:$fw\System.Threading.Tasks.dll",
        "/r:System.dll",
        "/r:System.Core.dll",
        "/r:System.Drawing.dll"
    )
    if (Test-Path $ico) { $cscArgs += "/win32icon:$ico" }
    $cscArgs += @("$PSScriptRoot\caintroller-core.cs", "$PSScriptRoot\caintroller.cs", $info)
    & "$fw\csc.exe" @cscArgs
    $code = $LASTEXITCODE
}
finally {
    Remove-Item $info -ErrorAction SilentlyContinue
}
exit $code
