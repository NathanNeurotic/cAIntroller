# Builds caintroller.exe and cAIntroller-gui.exe with the C# compiler included with Windows.
# Pass -BuildInstaller to also compile cAIntroller-setup.exe using Inno Setup (ISCC.exe).
param(
    [string]$Out = "$PSScriptRoot\caintroller.exe",
    [string]$GuiOut = "",
    [string]$Version = "local build",
    [switch]$BuildInstaller,
    [string]$FirmwareDir = "",
    [string]$BlueRetroDir = ""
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
        "/r:System.Drawing.dll",
        "/r:System.Runtime.Serialization.dll"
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

    if ($BuildInstaller) {
        $iscc = Get-Command ISCC.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
        if (-not $iscc) {
            foreach ($candidate in @(
                "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
                "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
            )) {
                if (Test-Path $candidate) { $iscc = $candidate; break }
            }
        }
        if (-not $iscc) {
            Write-Error "Inno Setup (ISCC.exe) not found. Install it with: winget install JRSoftware.InnoSetup"
            exit 1
        }
        $stage = Join-Path ([IO.Path]::GetTempPath()) "caintroller-stage-$PID"
        New-Item -ItemType Directory -Force -Path "$stage\docs" | Out-Null
        try {
            Copy-Item $Out "$stage\caintroller.exe"
            Copy-Item $GuiOut "$stage\cAIntroller-gui.exe"
            Copy-Item "$PSScriptRoot\start.cmd", "$PSScriptRoot\README.md", "$PSScriptRoot\AGENT-PROMPT.md", "$PSScriptRoot\LICENSE", "$PSScriptRoot\bridge\install.py", "$PSScriptRoot\bridge\watch.py" $stage
            Copy-Item "$PSScriptRoot\docs\*.md", "$PSScriptRoot\docs\screen.png" "$stage\docs"

            $fwSource = $FirmwareDir
            $usedPioFallback = $false
            if (-not $fwSource) {
                if (Test-Path "$PSScriptRoot\pkg\cAIntroller\firmware\firmware.bin") { $fwSource = "$PSScriptRoot\pkg\cAIntroller\firmware" }
                elseif (Test-Path "$PSScriptRoot\bridge\.pio\build\bridge\firmware.bin") { $fwSource = "$PSScriptRoot\bridge\.pio\build\bridge"; $usedPioFallback = $true }
            }
            if ($fwSource -and (Test-Path $fwSource)) {
                New-Item -ItemType Directory -Force -Path "$stage\firmware" | Out-Null
                Copy-Item "$fwSource\*.bin" "$stage\firmware" -ErrorAction SilentlyContinue
                Copy-Item "$fwSource\NimBLE-*.txt" "$stage\firmware" -ErrorAction SilentlyContinue
                if (-not (Test-Path "$stage\firmware\boot_app0.bin")) {
                    $bootApp0 = Join-Path $env:USERPROFILE ".platformio\packages\framework-arduinoespressif32\tools\partitions\boot_app0.bin"
                    if (Test-Path $bootApp0) {
                        Copy-Item $bootApp0 "$stage\firmware\boot_app0.bin"
                    } elseif ($usedPioFallback) {
                        Write-Warning "boot_app0.bin not found in $fwSource or PlatformIO packages; install.py requires boot_app0.bin."
                    }
                }
            } else {
                Write-Warning "No firmware directory found; cAIntroller-setup.exe will not include firmware\firmware.bin (pass -FirmwareDir to include it)."
            }

            $brSource = $BlueRetroDir
            if (-not $brSource -and (Test-Path "$PSScriptRoot\pkg\cAIntroller\blueretro")) {
                $brSource = "$PSScriptRoot\pkg\cAIntroller\blueretro"
            }
            if ($brSource -and (Test-Path $brSource)) {
                Copy-Item $brSource "$stage\blueretro" -Recurse
            } else {
                Write-Warning "No BlueRetro firmware directory found; cAIntroller-setup.exe will not include blueretro\ (pass -BlueRetroDir to include it)."
            }

            & $iscc "/DAppVersion=$Version" "/DSourceDir=$stage" "/DOutputDir=$PSScriptRoot" "$PSScriptRoot\installer\cAIntroller.iss"
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
        finally {
            Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
        }
    }
    $code = 0
}
finally {
    Remove-Item $info -ErrorAction SilentlyContinue
}
exit $code
