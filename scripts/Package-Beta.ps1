param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^(?<numeric>[0-9]+\.[0-9]+\.[0-9]+)(?:-beta\.[1-9][0-9]*)?$') { throw 'Expected a version like 0.2.12 or 0.2.12-beta.1.' }
$numeric = $Matches.numeric
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $destination = Join-Path $root 'artifacts/beta/app'
    $output = Join-Path $root 'artifacts/beta'
    # Start clean so files from an earlier publish never end up in the ZIP (the updater never removes extra files).
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
    [xml]$props = Get-Content Directory.Build.props -Raw
    $runtime = [string]$props.Project.PropertyGroup.BundledRuntimeVersion
    if ($runtime -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Directory.Build.props needs a BundledRuntimeVersion like 10.0.15.' }
    # Runtime-specific publish locks are retained as release evidence. Main CI uses committed solution locks.
    dotnet restore src/DegenHub.App/DegenHub.App.csproj -r win-x64 --force-evaluate -p:SelfContained=true -p:RuntimeFrameworkVersion=$runtime -p:NuGetLockFilePath=packages.win-x64.lock.json -p:NuGetAudit=true
    if ($LASTEXITCODE) { throw 'Runtime restore or vulnerability audit failed.' }
    dotnet publish src/DegenHub.App/DegenHub.App.csproj -c Release -r win-x64 --self-contained true --no-restore -p:RuntimeFrameworkVersion=$runtime -p:NuGetLockFilePath=packages.win-x64.lock.json -o $destination
    if ($LASTEXITCODE) { throw 'Self-contained publish failed.' }
    foreach ($name in @('README.md','SECURITY.md','THIRD-PARTY-NOTICES.md','RELEASE-NOTES.md','LICENSE','CODE-SIGNING-POLICY.md')) { Copy-Item -LiteralPath $name -Destination $destination }
    $licenseDirectory = Join-Path $destination 'licenses'
    New-Item -ItemType Directory -Path $licenseDirectory -Force | Out-Null
    Copy-Item src/DegenHub.App/Assets/Fonts/*-OFL.txt -Destination $licenseDirectory
    # Exercise the real packaged host/runtime with a noninteractive diagnostic entrypoint.
    $smoke = Start-Process -FilePath (Join-Path $destination 'DegenHub.App.exe') -ArgumentList '--beta-smoke-test' -PassThru -WindowStyle Hidden
    if (-not $smoke.WaitForExit(60000)) { $smoke.Kill($true); throw 'Packaged host smoke test timed out after 60 seconds.' }
    if ($smoke.ExitCode -ne 0) { throw 'Packaged host smoke test failed.' }
    $zip = Join-Path $output "DegenHub-$Version-win-x64.zip"
    Compress-Archive -Path (Join-Path $destination '*') -DestinationPath $zip
    $candidates = @(
      'C:/Program Files/Inno Setup 7/ISCC.exe',
      'C:/Program Files (x86)/Inno Setup 6/ISCC.exe',
      'C:/Program Files/Inno Setup 6/ISCC.exe'
    )
    $compiler = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $compiler) { throw 'Inno Setup compiler is missing from the build runner.' }
    & $compiler "/DAppVersion=$Version" "/DNumericVersion=$numeric" "/DSourceDir=$destination" "/DOutputDir=$output" packaging/DegenHub.iss
    if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
    $installer = Join-Path $output "DegenHub-Setup-$Version-x64.exe"
    if (-not (Test-Path -LiteralPath $installer)) { throw 'Expected installer was not produced.' }
    $locks = @(Get-ChildItem -LiteralPath src -Recurse -Filter packages.win-x64.lock.json | ForEach-Object {
        @{path=[IO.Path]::GetRelativePath($root,$_.FullName);lock=(Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json)}
    })
    $locks | ConvertTo-Json -Depth 50 | Set-Content (Join-Path $output 'publish-locks.json') -Encoding utf8
    $names = @("DegenHub-$Version-win-x64.zip","DegenHub-Setup-$Version-x64.exe",'publish-locks.json')
    $sums = foreach ($name in $names) { (Get-FileHash -LiteralPath (Join-Path $output $name) -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $name }
    $sums | Set-Content (Join-Path $output 'SHA256SUMS.txt') -Encoding ascii
    Write-Output "Packaged unsigned DegenHub beta $Version. No installer was executed."
} finally { Pop-Location }
