#Requires -Version 7
<#
Signs DegenHub releases for in-app self-updates and publishes them.

The "Prepare DegenHub release draft" workflow builds each release as a draft with an unsigned update-manifest.json. This
script runs on the maintainer's PC, where the private signing key lives (never on GitHub). It checks the draft
against the pushed commit, its SHA256SUMS.txt and the manifest, signs the exact manifest bytes (RSA-PSS SHA-256),
uploads update-manifest.sig.json and publishes the release, which sends the Discord announcement. DegenHub only
installs updates whose manifest is signed by a key pinned in src/DegenHub.App/Assets/update-trust.json, so someone
who controls only GitHub (the account, a token or the workflow) can't publish an in-app update by themselves: the
maintainer still has to run this script.

What the signature attests: that the maintainer approved this exact package. It does not prove the package was built
only from the reviewed source. The draft's ZIP, SHA256SUMS.txt and manifest all come from the same CI job, so the checks
below (draft vs. pushed commit, ZIP vs. SHA256SUMS.txt, manifest vs. ZIP) catch a mismatched or stale draft, but not a
package that a compromised workflow, runner or build-time dependency built with extra code. This script would sign that
package too. For that assurance, rebuild the commit locally (builds are deterministic) and compare the ZIP's SHA-256
with SHA256SUMS.txt before signing.

  ./scripts/Sign-Release.ps1 -Version 0.2.15     Sign and publish the draft for that version.
  ./scripts/Sign-Release.ps1 -Version ... -NoPublish   Sign and upload the signature, but leave it a draft.
  ./scripts/Sign-Release.ps1 -NewKey             Create the RSA 3072 signing key (once). Writes a backup to move offline.
  ./scripts/Sign-Release.ps1 -Restore <pem>      Load the key from a backup on a new or rebuilt PC.

The key is stored in %USERPROFILE%\.release-signing, encrypted with Windows DPAPI for the current Windows account,
in a folder only that account and SYSTEM can open. Nothing secret is printed or written to this repository.
#>
[CmdletBinding(DefaultParameterSetName = 'Sign')]
param(
    [Parameter(ParameterSetName = 'Sign', Mandatory)][string]$Version,
    [Parameter(ParameterSetName = 'Sign')][switch]$NoPublish,
    [Parameter(ParameterSetName = 'NewKey', Mandatory)][switch]$NewKey,
    [Parameter(ParameterSetName = 'Restore', Mandatory)][string]$Restore
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Security

$Repo = 'remicks/DegenHub'
$Branch = 'main'
$KeyName = 'DegenHub'
$Root = Split-Path -Parent $PSScriptRoot
$TrustFile = Join-Path $Root 'src\DegenHub.App\Assets\update-trust.json'
$KeyFolder = Join-Path $HOME '.release-signing'
$KeyFile = Join-Path $KeyFolder "$KeyName.key"
$BackupFile = Join-Path $KeyFolder "$KeyName-BACKUP-private-key.pem"
$Entropy = [Text.Encoding]::UTF8.GetBytes("$KeyName update signing v1")
$ManifestName = 'update-manifest.json'
$SignatureName = 'update-manifest.sig.json'

# Must match UpdateManifestVerifier.KeyId: lowercase hex SHA-256 of the SubjectPublicKeyInfo.
function Get-KeyId([Security.Cryptography.RSA]$Key) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Key.ExportSubjectPublicKeyInfo())).ToLowerInvariant()
}

function Get-PinnedKey {
    $keys = @((Get-Content -LiteralPath $TrustFile -Raw | ConvertFrom-Json).Keys)
    if ($keys.Count -ne 1) { throw "Expected exactly one pinned key in $TrustFile." }
    return $keys[0]
}

function Protect-KeyFolder {
    New-Item -ItemType Directory -Force -Path $KeyFolder | Out-Null
    $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    icacls $KeyFolder /inheritance:r /grant:r "*${me}:(OI)(CI)F" '*S-1-5-18:(OI)(CI)F' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not restrict the key folder.' }
}

function Save-Key([Security.Cryptography.RSA]$Key) {
    Protect-KeyFolder
    $pkcs8 = $Key.ExportPkcs8PrivateKey()
    try { [IO.File]::WriteAllBytes($KeyFile, [Security.Cryptography.ProtectedData]::Protect($pkcs8, $Entropy, 'CurrentUser')) }
    finally { [Array]::Clear($pkcs8, 0, $pkcs8.Length) }
}

function Open-Key {
    if (-not (Test-Path -LiteralPath $KeyFile)) { throw "No signing key at $KeyFile. Create one with -NewKey or load a backup with -Restore." }
    $pkcs8 = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($KeyFile), $Entropy, 'CurrentUser')
    try { $key = [Security.Cryptography.RSA]::Create(); $key.ImportPkcs8PrivateKey($pkcs8, [ref]$null) | Out-Null; return $key }
    finally { [Array]::Clear($pkcs8, 0, $pkcs8.Length) }
}

function Test-ManifestSignature([string]$PublicKeyPem, [byte[]]$Manifest, [byte[]]$SignatureJson) {
    $signature = [Text.Encoding]::UTF8.GetString($SignatureJson) | ConvertFrom-Json
    $verifier = [Security.Cryptography.RSA]::Create()
    try {
        $verifier.ImportFromPem($PublicKeyPem)
        if ($signature.Algorithm -cne 'rsa-pss-sha256' -or $signature.KeyId -cne (Get-KeyId $verifier)) { return $false }
        return $verifier.VerifyData($Manifest, [Convert]::FromBase64String($signature.Signature), 'SHA256', [Security.Cryptography.RSASignaturePadding]::Pss)
    } finally { $verifier.Dispose() }
}

if ($NewKey) {
    if (Test-Path -LiteralPath $KeyFile) { throw "A signing key already exists at $KeyFile. Replacing it would stop in-app updates for every installed copy, so this script won't do it." }
    $key = [Security.Cryptography.RSA]::Create(3072)
    try {
        Save-Key $key
        [IO.File]::WriteAllText($BackupFile, $key.ExportPkcs8PrivateKeyPem() + "`n")
        Write-Output "Signing key saved (DPAPI, this Windows account only): $KeyFile"
        Write-Output "Backup to move offline, then delete from this PC: $BackupFile"
        Write-Output "Key id: $(Get-KeyId $key)"
        Write-Output "Public key PEM (pin it in $TrustFile):"
        Write-Output $key.ExportSubjectPublicKeyInfoPem()
    } finally { $key.Dispose() }
    return
}

if ($Restore) {
    if (Test-Path -LiteralPath $KeyFile) { throw "A signing key already exists at $KeyFile." }
    $key = [Security.Cryptography.RSA]::Create()
    try {
        $key.ImportFromPem((Get-Content -LiteralPath $Restore -Raw))
        if ((Get-KeyId $key) -cne (Get-PinnedKey).Id) { throw 'This backup does not match the key pinned in update-trust.json. Nothing was saved.' }
        Save-Key $key
        Write-Output "Signing key restored to $KeyFile. You can move the backup offline again."
    } finally { $key.Dispose() }
    return
}

# --- Sign and publish a draft release ---
if ($Version -notmatch '^\d+\.\d+\.\d+(-beta\.[1-9]\d*)?$') { throw "Unsupported version '$Version'." }
$tag = "v$Version"
$package = "DegenHub-$Version-win-x64.zip"
$installer = "DegenHub-Setup-$Version-x64.exe"

Push-Location $Root
try {
    git fetch -q origin $Branch; if ($LASTEXITCODE -ne 0) { throw 'git fetch failed.' }
    $head = (git rev-parse HEAD).Trim(); $remote = (git rev-parse "origin/$Branch").Trim()
    if (git status --porcelain --untracked-files=no) { throw "The working tree has uncommitted changes. Sign only from a clean checkout of $Branch." }
    if ($head -ne $remote) { throw "This checkout ($head) isn't origin/$Branch ($remote)." }
    [xml]$props = Get-Content -LiteralPath Directory.Build.props -Raw
    $channel = [string]$props.Project.PropertyGroup.DegenHubReleaseChannel
    if ([string]$props.Project.PropertyGroup.Version -cne $Version -or $channel -cnotin @('beta', 'stable')) { throw 'Version or publication channel does not match the signed checkout.' }
} finally { Pop-Location }

$release = gh release view $tag --repo $Repo --json isDraft,isPrerelease,targetCommitish,assets | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not $release) { throw "No release $tag found. Wait for the release workflow to finish building the draft." }
if (-not $release.isDraft) { throw "$tag is already published. Signatures are added only to drafts." }
if ($release.isPrerelease -ne ($channel -ceq 'beta')) { throw 'Draft prerelease status does not match the release channel in this checkout.' }
if ($release.targetCommitish -ne $head) { throw "The draft was built from $($release.targetCommitish), not this checkout ($head). Nothing was signed." }
$assetNames = @($release.assets | ForEach-Object name)
if ($assetNames -contains $SignatureName) { throw "$tag already has a signature. Delete it by hand only if you're sure it's wrong." }
$expected = @($package, $installer, 'publish-locks.json', 'SHA256SUMS.txt', $ManifestName)
$unexpected = @($assetNames | Where-Object { $expected -cnotcontains $_ }) + @($expected | Where-Object { $assetNames -cnotcontains $_ })
if ($unexpected) { throw "The draft's files aren't the expected set: $($unexpected -join ', ')" }

$work = Join-Path ([IO.Path]::GetTempPath()) ("degenhub-sign-" + [Guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    gh release download $tag --repo $Repo --dir $work; if ($LASTEXITCODE -ne 0) { throw 'Downloading the draft files failed.' }
    $listed = @{}
    foreach ($line in (Get-Content -LiteralPath (Join-Path $work 'SHA256SUMS.txt'))) {
        $line = $line.Trim(); if (-not $line) { continue }
        if ($line -notmatch '^([0-9a-fA-F]{64})\s+\*?([^\\/:"]+)$') { throw "Unexpected checksum line: $line" }
        $listed[$Matches[2]] = $Matches[1].ToLowerInvariant()
    }
    foreach ($name in @($package, $installer, 'publish-locks.json')) {
        if (-not $listed.ContainsKey($name)) { throw "SHA256SUMS.txt doesn't list $name." }
        $actual = (Get-FileHash -LiteralPath (Join-Path $work $name) -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $listed[$name]) { throw "$name doesn't match its checksum." }
    }

    # The manifest must describe exactly this package, version and commit, and still be fresh.
    $manifestBytes = [IO.File]::ReadAllBytes((Join-Path $work $ManifestName))
    if ($manifestBytes.Length -gt 16384) { throw 'The manifest is too large.' }
    $manifest = [Text.Encoding]::UTF8.GetString($manifestBytes) | ConvertFrom-Json -DateKind String
    $zip = Get-Item -LiteralPath (Join-Path $work $package)
    $expires = [DateTimeOffset]::Parse($manifest.ExpiresUtc, [Globalization.CultureInfo]::InvariantCulture)
    $problems = @()
    if ($manifest.SchemaVersion -ne 1 -or $manifest.AppId -cne 'degenhub' -or $manifest.Repository -cne $Repo) { $problems += 'identity' }
    if ($manifest.Tag -cne $tag -or $manifest.Version -cne $Version) { $problems += 'version' }
    if ($manifest.Channel -cne $(if ($release.isPrerelease) { 'beta' } else { 'stable' })) { $problems += 'channel' }
    if ($manifest.Architecture -cne 'win-x64' -or $manifest.Asset -cne $package) { $problems += 'package name' }
    if ($manifest.SizeBytes -ne $zip.Length -or $manifest.Sha256 -cne $listed[$package]) { $problems += 'package size or hash' }
    if ($manifest.SourceCommit -cne $head) { $problems += 'source commit' }
    if ($expires -lt [DateTimeOffset]::UtcNow.AddDays(2)) { $problems += 'expiry (rebuild the draft to get a fresh manifest)' }
    if ($problems) { throw "The draft's manifest doesn't match the release: $($problems -join ', '). Nothing was signed." }
    Write-Output "Checked the $tag draft: 3 files match SHA256SUMS.txt and the manifest describes $package from $head (expires $($expires.ToString('yyyy-MM-dd')))."

    $pinned = Get-PinnedKey
    $key = Open-Key
    try {
        if ((Get-KeyId $key) -cne $pinned.Id) { throw 'The signing key on this PC does not match the key pinned in update-trust.json.' }
        $signature = [Convert]::ToBase64String($key.SignData($manifestBytes, 'SHA256', [Security.Cryptography.RSASignaturePadding]::Pss))
        $signatureJson = [Text.Encoding]::UTF8.GetBytes('{"KeyId":"' + $pinned.Id + '","Algorithm":"rsa-pss-sha256","Signature":"' + $signature + '"}')
    } finally { $key.Dispose() }
    if (-not (Test-ManifestSignature $pinned.PublicKeyPem $manifestBytes $signatureJson)) { throw 'The new signature did not verify. Nothing was uploaded.' }
    $sigFile = Join-Path $work $SignatureName
    [IO.File]::WriteAllBytes($sigFile, $signatureJson)
    gh release upload $tag $sigFile --repo $Repo; if ($LASTEXITCODE -ne 0) { throw 'Uploading the signature failed.' }
    Write-Output "Signed $ManifestName for $tag and uploaded $SignatureName."
} finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }

if ($NoPublish) { Write-Output "$tag is signed and stays a draft. Publish it with: gh release edit $tag --repo $Repo --draft=false"; return }
# A prerelease draft stays a prerelease.
gh release edit $tag --repo $Repo --draft=false; if ($LASTEXITCODE -ne 0) { throw 'Publishing failed. The signed draft is unchanged.' }

# Check what everyone now downloads, without GitHub credentials.
$base = "https://github.com/$Repo/releases/download/$tag"
$publicManifest = (Invoke-WebRequest -Uri "$base/$ManifestName" -UseBasicParsing -MaximumRedirection 5).Content
if ($publicManifest -is [string]) { $publicManifest = [Text.Encoding]::UTF8.GetBytes($publicManifest) }
$publicSig = (Invoke-WebRequest -Uri "$base/$SignatureName" -UseBasicParsing -MaximumRedirection 5).Content
if ($publicSig -is [string]) { $publicSig = [Text.Encoding]::UTF8.GetBytes($publicSig) }
if (-not (Test-ManifestSignature (Get-PinnedKey).PublicKeyPem ([byte[]]$publicManifest) ([byte[]]$publicSig))) { throw "Published $tag, but its public signature did not verify. Check the release now." }
Write-Output "Published $tag. The public signature verifies; the Discord announcement workflow starts on publish."
