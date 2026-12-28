# Compiles and runs the zero-dependency C# test suite in an isolated temp directory.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:WINDIR\System32\WinMetadata"
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("caintroller-test-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

try {
    $refs = @(
        "/define:CAINTROLLER_TESTS",
        "/r:$md\Windows.Foundation.winmd",
        "/r:$md\Windows.Devices.winmd",
        "/r:$fw\System.Runtime.dll",
        "/r:$fw\System.Runtime.WindowsRuntime.dll",
        "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll",
        "/r:$fw\System.Threading.Tasks.dll",
        "/r:System.dll",
        "/r:System.Core.dll",
        "/r:System.Drawing.dll",
        "/r:System.Runtime.Serialization.dll",
        "/r:System.Windows.Forms.dll"
    )

    $corePath = Join-Path $root "caintroller-core.cs"
    $cliPath = Join-Path $root "caintroller.cs"
    $guiPath = Join-Path $root "caintroller-gui.cs"
    $icoPath = Join-Path $root "assets\caintroller.ico"
    $iconArg = if (Test-Path $icoPath) { "/win32icon:$icoPath" } else { $null }

    # Build isolated copies of caintroller.exe and cAIntroller-gui.exe when core exists.
    if (Test-Path $corePath) {
        $cliArgs = @("/nologo", "/platform:x64", "/out:$tmp\caintroller.exe") + $refs + @($corePath, $cliPath)
        if ($iconArg) { $cliArgs += $iconArg }
        & "$fw\csc.exe" @cliArgs
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

        if (Test-Path $guiPath) {
            $guiArgs = @("/nologo", "/platform:x64", "/target:winexe", "/out:$tmp\cAIntroller-gui.exe") + $refs + @($corePath, $guiPath)
            if ($iconArg) { $guiArgs += $iconArg }
            & "$fw\csc.exe" @guiArgs
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
    }

    $testSources = @((Join-Path $PSScriptRoot "caintroller-tests.cs"))
    if (Test-Path $corePath) { $testSources += $corePath }

    $testExe = Join-Path $tmp "caintroller-tests.exe"
    $testArgs = @("/nologo", "/platform:x64", "/out:$testExe") + $refs + $testSources
    & "$fw\csc.exe" @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $env:CAINTROLLER_TEST_BIN = $tmp
    & $testExe
    exit $LASTEXITCODE
}
finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
