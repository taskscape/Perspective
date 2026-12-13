# Reuse one packaging path locally and on Windows runners so the shipped version matches the app.
[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.0.0',
    [string]$Compiler
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Handle both the versioned Inno Setup installation path and custom PATH installations.
if (-not $Compiler) {
    $Compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    if (-not $Compiler) {
        $Compiler = @(
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
            "${env:ProgramFiles(x86)}\Inno Setup\ISCC.exe"
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
        ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
}
if (-not $Compiler) { throw 'Install Inno Setup 6.3 or later or pass -Compiler with the full ISCC.exe path.' }

# The full runtime is bundled for offline use on machines without .NET Desktop installed.
$publish = Join-Path $root 'publish'
$publishArgs = @(
    'publish', (Join-Path $root 'Plumb\Plumb.csproj'), '-c', 'Release', '-r', 'win-x64',
    '--self-contained', 'true', '-o', $publish, "-p:Version=$Version", "-p:FileVersion=$Version.0",
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true'
)
& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

# Refuse stale or incorrectly stamped binaries even if the build folder already existed.
$app = Get-Item -LiteralPath (Join-Path $publish 'Plumb.exe')
if ($app.VersionInfo.FileVersion -ne "$Version.0") { throw "Unexpected Plumb version $($app.VersionInfo.FileVersion)." }
& $Compiler /Q "/DAppVersion=$Version" (Join-Path $PSScriptRoot 'Plumb.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }
$setup = Get-Item -LiteralPath (Join-Path $PSScriptRoot "Output\Plumb-$Version-win-x64-Setup.exe")
# Inno Setup pads the version resource with spaces on some compiler versions.
if ($setup.VersionInfo.FileVersion.Trim() -ne "$Version.0") { throw "Unexpected installer version $($setup.VersionInfo.FileVersion)." }

# Publish the digest in a portable text format for independent download verification.
$hash = (Get-FileHash -LiteralPath $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$($setup.FullName).sha256" -Encoding ascii -Value "$hash  $($setup.Name)"
Write-Host "Built $($setup.FullName)"
