# Builds caintroller.exe and cAIntroller-gui.exe with the C# compiler included with Windows.
param(
    [string]$Out = "$PSScriptRoot\caintroller.exe",
    [string]$GuiOut = "",
    [string]$Version = "local build"
)
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:WINDIR\System32\WinMetadata"
$info = Join-Path ([IO.Path]::GetTempPath()) "caintroller-version-$PID.cs"
$ico = Join-Path $PSScriptRoot "assets\caintroller.ico"
if (-not $GuiOut) {
    $outDir = Split-Path -Parent $Out
    if (-not $outDir) { $outDir = $PSScriptRoot }
    $GuiOut = Join-Path $outDir "cAIntroller-gui.exe"
}
Set-Content $info "[assembly: System.Reflection.AssemblyTitle(`"cAIntroller`")][assembly: System.Reflection.AssemblyInformationalVersion(`"$Version`")]"
try {
    $commonRefs = @(
        "/nologo",
        "/platform:x64",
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
    $iconArgs = if (Test-Path $ico) { @("/win32icon:$ico") } else { @() }

    $cliArgs = @("/out:$Out") + $commonRefs + $iconArgs + @("$PSScriptRoot\caintroller-core.cs", "$PSScriptRoot\caintroller.cs", $info)
    & "$fw\csc.exe" @cliArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $guiSrc = Join-Path $PSScriptRoot "caintroller-gui.cs"
    if (Test-Path $guiSrc) {
        $guiArgs = @("/target:winexe", "/out:$GuiOut") + $commonRefs + @("/r:System.Windows.Forms.dll") + $iconArgs + @("$PSScriptRoot\caintroller-core.cs", $guiSrc, $info)
        & "$fw\csc.exe" @guiArgs
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    $code = 0
}
finally {
    Remove-Item $info -ErrorAction SilentlyContinue
}
exit $code
