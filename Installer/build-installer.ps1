$ErrorActionPreference = "Stop"

# Set working directory to script location
Set-Location $PSScriptRoot

if (Get-Command "cargo" -ErrorAction SilentlyContinue) {
    Write-Host "Building native Revit converter (viewlib_rvt.dll)..."
    Push-Location ..\ViewLIB.RvtNative
    cargo build --release --target x86_64-pc-windows-msvc
    Pop-Location
} else {
    Write-Warning "Rust/Cargo not found. Skipping viewlib_rvt.dll native build (ViewLIB will build without the offline RVT DLL)."
}

Write-Host "Publishing ViewLIB..."
dotnet publish ..\ViewLIB\ViewLIB.csproj -c Release -r win-x64 --self-contained true -o publish\ViewLIB

Write-Host "Publishing ViewLIB.RevitAddin..."
dotnet publish ..\ViewLIB.RevitAddin\ViewLIB.RevitAddin.csproj -c Release -o publish\ViewLIB.RevitAddin

Write-Host "Compiling installer with Inno Setup..."
$iscc = "C:\Users\joaov\AppData\Local\Programs\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) {
    $iscc = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
}

if (-not $iscc) {
    Write-Error "ISCC.exe not found. Please install Inno Setup 6 or add it to your PATH."
    exit 1
}

& $iscc "ViewLIB.iss"

Write-Host "Build complete! Installer is in the Output directory."
