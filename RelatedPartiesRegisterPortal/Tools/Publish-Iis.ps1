# Windows PowerShell 5.1 or newer; no PowerShell 7 requirement.
# Run from any directory. Only non-secret environment settings enter the ZIP.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('UAT', 'PROD')][string]$Target,
    [Parameter(Mandatory)][string]$ApiBaseUrl,
    [Parameter(Mandatory)][string]$Authority,
    [Parameter(Mandatory)][string]$ClientId,
    [Parameter(Mandatory)][string]$PublicHost,
    [Parameter(Mandatory)][string]$OutputZip
)
$ErrorActionPreference = 'Stop'
$Target = $Target.ToUpperInvariant()

function Assert-HttpsUrl([string]$Value, [string]$Name, [bool]$RequireTrailingSlash) {
    $uri = $null
    if ($Value -ne $Value.Trim() -or
        -not [Uri]::TryCreate($Value, [UriKind]::Absolute, [ref]$uri) -or
        $uri.Scheme -ne 'https' -or $uri.IsLoopback -or
        $uri.UserInfo -or $uri.Query -or $uri.Fragment -or
        ($RequireTrailingSlash -and -not $uri.AbsolutePath.EndsWith('/'))) {
        throw "$Name must be a non-loopback HTTPS URL without credentials, query or fragment (API base must end in /)."
    }
}
Assert-HttpsUrl $ApiBaseUrl 'ApiBaseUrl' $true
Assert-HttpsUrl $Authority 'Authority' $false
if ([string]::IsNullOrWhiteSpace($ClientId) -or $ClientId -ne $ClientId.Trim()) {
    throw 'ClientId is required.'
}
if ([Uri]::CheckHostName($PublicHost) -ne [UriHostNameType]::Dns -or
    $PublicHost -eq 'localhost' -or $PublicHost -notmatch '\.') {
    throw 'PublicHost must be the approved IIS DNS hostname, without scheme, port, path or wildcard.'
}
$zip = [IO.Path]::GetFullPath($OutputZip)
if ([IO.Path]::GetExtension($zip) -ne '.zip') { throw 'OutputZip must end in .zip.' }
if (Test-Path -LiteralPath $zip) { throw 'Output ZIP already exists. Choose a new name or remove the old file explicitly.' }
$project = Join-Path (Split-Path -Parent $PSScriptRoot) 'RelatedPartiesRegisterPortal.csproj'
$stage = Join-Path ([IO.Path]::GetTempPath()) ('rpr-iis-' + [Guid]::NewGuid().ToString('N'))
$temporaryZip = $zip + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
try {
    New-Item -ItemType Directory -Path $stage | Out-Null
    & dotnet publish $project -c Release -o $stage
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }
    $configPath = Join-Path $stage 'appsettings.json'
    $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    $config.Apis.BaseUrl = $ApiBaseUrl
    $config.Authentication.Authority = $Authority
    $config.Authentication.ClientId = $ClientId
    $config.Authentication.ClientSecret = ''
    $config | Add-Member -NotePropertyName AllowedHosts -NotePropertyValue $PublicHost -Force
    $config | Add-Member -NotePropertyName Deployment -NotePropertyValue ([PSCustomObject]@{ Target = $Target }) -Force
    # Approved topology: a single IIS worker per environment; no shared cache.
    $config | Add-Member -NotePropertyName AuthenticationSession -NotePropertyValue ([PSCustomObject]@{ Mode = 'SingleWorker' }) -Force
    [IO.File]::WriteAllText($configPath, ($config | ConvertTo-Json -Depth 20), ([System.Text.UTF8Encoding]::new($false)))
    # Do not package environment overrides or personal development artifacts.
    Get-ChildItem -LiteralPath $stage -Filter 'appsettings.*.json' -File | ForEach-Object {
        throw "Unexpected published environment override: $($_.Name). Inspect it before packaging."
    }
    foreach ($file in @('web.config', 'DATA_CORE.dll', 'appsettings.json')) {
        if (-not (Test-Path -LiteralPath (Join-Path $stage $file))) { throw "Publish output is missing $file." }
    }
    New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($zip)) | Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $temporaryZip)
    [IO.File]::Move($temporaryZip, $zip)
    Write-Host "Published $Target IIS package: $zip"
    $runtime = if ($Target -eq 'UAT') { 'Development' } else { 'Production' }
    Write-Host "Set ASPNETCORE_ENVIRONMENT=$runtime and Authentication__ClientSecret on IIS. Use one IIS worker per environment and an IIS-managed protected Data Protection key ring."
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    if (Test-Path -LiteralPath $temporaryZip) { Remove-Item -LiteralPath $temporaryZip -Force }
}
