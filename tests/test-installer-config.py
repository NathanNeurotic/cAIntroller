"""Validation tests for installer/cAIntroller.iss, build.ps1, and .github/workflows/release.yml."""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
ISS = ROOT / "installer" / "cAIntroller.iss"
WORKFLOW = ROOT / ".github" / "workflows" / "release.yml"
BUILD_PS1 = ROOT / "build.ps1"


def normalize_path_entry(entry: str) -> str:
    s = entry.strip()
    if len(s) >= 2 and s[0] == '"' and s[-1] == '"':
        s = s[1:-1].strip()
    while len(s) > 3 and s.endswith("\\"):
        s = s[:-1]
    return s.lower()


def add_dir_to_path(orig_path: str, target_dir: str) -> str:
    target_norm = normalize_path_entry(target_dir)
    parts = [p.strip() for p in orig_path.split(";") if p.strip()]
    for p in parts:
        if normalize_path_entry(p) == target_norm:
            return orig_path
    clean_target = target_dir.strip()
    while len(clean_target) > 3 and clean_target.endswith("\\"):
        clean_target = clean_target[:-1]
    base = orig_path.rstrip(" ;")
    return clean_target if not base else base + ";" + clean_target


def remove_dir_from_path(orig_path: str, target_dir: str) -> str:
    target_norm = normalize_path_entry(target_dir)
    found = False
    kept = []
    for p in orig_path.split(";"):
        if not p.strip():
            continue
        if normalize_path_entry(p) == target_norm:
            found = True
        else:
            kept.append(p)
    if not found:
        return orig_path
    return ";".join(kept)


def test_path_helpers():
    d = r"C:\Users\alice\AppData\Local\cAIntroller"
    assert add_dir_to_path("", d) == d
    assert add_dir_to_path("C:\\Tools;C:\\Users\\alice\\AppData\\Local\\cAIntroller\\", d) == "C:\\Tools;C:\\Users\\alice\\AppData\\Local\\cAIntroller\\"
    assert add_dir_to_path(r"C:\Tools;c:\users\alice\appdata\local\caintroller", d) == r"C:\Tools;c:\users\alice\appdata\local\caintroller"
    assert add_dir_to_path(f'C:\\Tools;"{d}"', d) == f'C:\\Tools;"{d}"'
    assert add_dir_to_path("C:\\Tools; ", d) == "C:\\Tools;" + d
    assert normalize_path_entry("D:\\") == "d:\\"
    with_similar = r"C:\Tools;C:\Users\alice\AppData\Local\cAIntroller-old"
    assert remove_dir_from_path(with_similar, d) == with_similar
    added = add_dir_to_path(with_similar, d)
    assert added == with_similar + ";" + d
    removed = remove_dir_from_path(added, d + "\\")
    assert removed == with_similar, f"must not strip prefix-matching sibling dir: {removed}"
    assert remove_dir_from_path(d, d) == ""


def test_iss_script():
    assert ISS.is_file(), f"missing {ISS}"
    text = ISS.read_text("utf-8")
    required = [
        "PrivilegesRequired=lowest",
        r"DefaultDirName={localappdata}\cAIntroller",
        "ArchitecturesAllowed=x64compatible",
        "ArchitecturesInstallIn64BitMode=x64compatible",
        "ChangesEnvironment=yes",
        "CloseApplications=yes",
        "RestartApplications=no",
        "OutputBaseFilename=cAIntroller-setup",
        "cAIntroller-gui.exe",
        "caintroller.exe",
        "desktopicon",
        "Flags: unchecked",
        "PrepareToInstall",
        "CurUninstallStepChanged",
        "usUninstall",
        "CheckForMutexes('Local\\cAIntroller-Bridge')",
        "AddDirToUserPath",
        "RemoveDirFromUserPath",
        "NormalizePathEntry",
        "Length(Result) > 3",
        "%localappdata%",
        "Found: Boolean",
        "ShouldRelaunchNormal",
        "ShouldRelaunchInTray",
        "/RELAUNCH",
        "/TRAY",
        "/port=",
        "RelaunchInTrayParams",
        "RelaunchNormalParams",
        "GetRelaunchPort",
        "IsValidComPort",
        "skipifnotsilent",
        "RegWriteExpandStringValue",
        r"Software\Microsoft\Windows\CurrentVersion\Run",
        "RegDeleteValue",
    ]
    for token in required:
        assert token in text, f"installer/cAIntroller.iss missing required token: {token}"
    assert "InitializeUninstall" not in text, "uninstall must not stop running app before confirmation"
    prepare = text.split("function PrepareToInstall", 1)[1].split("\nend;", 1)[0]
    assert "CheckForMutexes" in prepare.split("StopRunningInstance", 1)[1], "cancelled stop must block installation"
    assert "VersionInfoVersion=" not in text, "do not set numeric VersionInfoVersion from rolling string"


def test_release_workflow():
    text = WORKFLOW.read_text("utf-8")
    try:
        import yaml
    except ImportError as exc:
        raise AssertionError("PyYAML is required to validate release.yml; install with 'pip install pyyaml'") from exc
    data = yaml.safe_load(text)
    assert isinstance(data, dict) and "jobs" in data and "package" in data["jobs"] and "release" in data["jobs"]

    required = [
        "cAIntroller-setup.exe",
        "cAIntroller-setup.exe.sha256",
        "cAIntroller-windows.zip",
        "cAIntroller-windows.zip.sha256",
        "cAIntroller-gui.exe",
        "installer/cAIntroller.iss",
        "ISCC.exe",
        "--help",
        "sha256sum -c cAIntroller-setup.exe.sha256",
        "sha256sum -c cAIntroller-windows.zip.sha256",
    ]
    for token in required:
        assert token in text, f".github/workflows/release.yml missing required token: {token}"
    assert "Copy-Item docs $d/docs -Recurse" not in text, "must not recursively copy docs/superpowers into package"
    assert "docs/*.md" in text and "docs/screen.png" in text, "must explicitly copy docs/*.md and docs/screen.png"
    assert text.index("gh release edit rolling --draft=true") < text.index("gh release upload rolling package/* --clobber"), \
        "must hide rolling release as draft before uploading new assets"


def test_build_ps1_installer_switch():
    text = BUILD_PS1.read_text("utf-8")
    assert "BuildInstaller" in text, "build.ps1 missing -BuildInstaller switch"
    assert "ISCC.exe" in text, "build.ps1 missing ISCC.exe invocation"
    assert "FirmwareDir" in text, "build.ps1 missing -FirmwareDir parameter"
    assert "BlueRetroDir" in text, "build.ps1 missing -BlueRetroDir parameter"
    assert "Write-Warning" in text, "build.ps1 must warn when firmware or blueretro is missing"
    assert '$stage\\caintroller.exe' in text, "build.ps1 must stage CLI under canonical caintroller.exe name"
    assert '$stage\\cAIntroller-gui.exe' in text, "build.ps1 must stage GUI under canonical cAIntroller-gui.exe name"
    assert "boot_app0.bin" in text, "build.ps1 must stage boot_app0.bin in local PlatformIO fallback"


def main():
    tests = [
        ("test_path_helpers", test_path_helpers),
        ("test_iss_script", test_iss_script),
        ("test_release_workflow", test_release_workflow),
        ("test_build_ps1_installer_switch", test_build_ps1_installer_switch),
    ]
    failed = 0
    for name, fn in tests:
        try:
            fn()
            print(f"PASS {name}")
        except AssertionError as e:
            failed += 1
            print(f"FAIL {name}: {e}")
    print(f"{len(tests) - failed} passed, {failed} failed")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
