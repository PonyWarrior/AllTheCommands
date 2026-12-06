<#
.SYNOPSIS
  Builds All The Commands, stages a Waypoint-style package and installs it into LocalExile.

.EXAMPLE
  ./scripts/deploy.ps1                         # build + validate + install into D:\LocalExile-src
  ./scripts/deploy.ps1 -AuditOnly              # build + validate, show what would be installed
  ./scripts/deploy.ps1 -LocalExileRoot E:\LE   # different install
#>
param(
    [string]$LocalExileRoot = 'D:\LocalExile-src',
    [string]$LeceRoot = (Join-Path $PSScriptRoot '..\..\LocalExile-ClientExtender'),
    [switch]$AuditOnly
)

$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..')
$LeceRoot = Resolve-Path $LeceRoot
$pkg = Join-Path $repo 'artifacts\package'
$cfg = 'Release'
$tfm = 'net10.0'

Write-Host "==> Building ($cfg)" -ForegroundColor Cyan
dotnet build (Join-Path $repo 'AllTheCommands.slnx') -c $cfg "-p:LeceRoot=$LeceRoot" --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

Write-Host '==> Running tests' -ForegroundColor Cyan
dotnet test (Join-Path $repo 'AllTheCommands.slnx') -c $cfg "-p:LeceRoot=$LeceRoot" --no-build --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

# The Gateway entry point is compiled by LocalExile at load time; compile it here first when a built Gateway is around.
$gatewayBin = Join-Path $LocalExileRoot 'src\GameServer.Gateway\bin\Debug\net10.0'
if (Test-Path (Join-Path $gatewayBin 'GameServer.Gateway.dll')) {
    Write-Host "==> Compile-checking the Gateway entry point against $gatewayBin" -ForegroundColor Cyan
    dotnet build (Join-Path $repo 'tools\EntryCheck\EntryCheck.csproj') -c $cfg "-p:LeceRoot=$LeceRoot" "-p:LocalExileGatewayBin=$gatewayBin" --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The Gateway entry point does not compile against this LocalExile.' }
} else {
    Write-Host "==> Skipping the entry point compile check (no built Gateway in $gatewayBin)" -ForegroundColor Yellow
}

Write-Host "==> Staging package in $pkg" -ForegroundColor Cyan
if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
New-Item -ItemType Directory -Force $pkg | Out-Null

Copy-Item (Join-Path $repo 'mod.json'), (Join-Path $repo 'settings.json') $pkg

# Server half: our DLL, shared contracts, ServerBridge + Sdk, and the Roslyn entry .cs compiled by LocalExile's ModHost.
$serverOut = Join-Path $repo "src\Server\bin\$cfg\$tfm"
Get-ChildItem $serverOut -File | Where-Object { $_.Extension -in '.dll', '.cs' } | Copy-Item -Destination $pkg

# Client half: single self-contained client DLL (shared code is compiled in).
Copy-Item (Join-Path $repo "src\Client\bin\$cfg\$tfm\all-the-commands.Client.dll") $pkg

# Client payload (.ui overlays etc.).
Copy-Item (Join-Path $repo 'client') $pkg -Recurse

Write-Host '==> Validating package (nativemods validate)' -ForegroundColor Cyan
dotnet run --project (Join-Path $LeceRoot 'src\LocalExile.Client.Cli') -c $cfg '--' validate $pkg
if ($LASTEXITCODE -ne 0) { throw 'Validation failed.' }

$installArgs = @($pkg, $LocalExileRoot)
if ($AuditOnly) { $installArgs += '--audit-only' }

Write-Host "==> $(if ($AuditOnly) { 'Auditing' } else { 'Installing' }) into $LocalExileRoot" -ForegroundColor Cyan
dotnet (Join-Path $repo "tools\Installer\bin\$cfg\$tfm\atc-install.dll") @installArgs
if ($LASTEXITCODE -ne 0) { throw 'Install failed.' }
