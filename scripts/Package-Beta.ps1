param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^(?<numeric>[0-9]+\.[0-9]+\.[0-9]+)(?:-beta\.[1-9][0-9]*)?$') { throw 'Expected a version like 0.2.12 or 0.2.12-beta.1.' }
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
    Copy-Item src/DegenHub.App/Assets/Fonts/*-OFL.txt,src/DegenHub.App/Assets/Fonts/OFL-*.txt -Destination $licenseDirectory
    # Exercise the real packaged host/runtime with a noninteractive diagnostic entrypoint.
    $smoke = Start-Process -FilePath (Join-Path $destination 'DegenHub.App.exe') -ArgumentList '--beta-smoke-test' -PassThru -WindowStyle Hidden
    if (-not $smoke.WaitForExit(60000)) { $smoke.Kill($true); throw 'Packaged host smoke test timed out after 60 seconds.' }
    if ($smoke.ExitCode -ne 0) { throw 'Packaged host smoke test failed.' }
    $zip = Join-Path $output "DegenHub-$Version-win-x64.zip"
    Compress-Archive -Path (Join-Path $destination '*') -DestinationPath $zip
    # DegenHub-Setup is a single self-contained EXE with the portable ZIP embedded, like RustyLlama-Setup.
    $setupOut = Join-Path $root 'artifacts/beta/setup'
    dotnet restore src/DegenHub.Setup/DegenHub.Setup.csproj -r win-x64 --force-evaluate -p:SelfContained=true -p:RuntimeFrameworkVersion=$runtime -p:NuGetLockFilePath=packages.win-x64.lock.json -p:NuGetAudit=true
    if ($LASTEXITCODE) { throw 'Setup runtime restore or vulnerability audit failed.' }
    dotnet publish src/DegenHub.Setup/DegenHub.Setup.csproj -c Release -r win-x64 --self-contained true --no-restore -p:RuntimeFrameworkVersion=$runtime -p:NuGetLockFilePath=packages.win-x64.lock.json `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true "-p:AppZip=$zip" -o $setupOut
    if ($LASTEXITCODE) { throw 'Setup publish failed.' }
    $installer = Join-Path $output "DegenHub-Setup-$Version-x64.exe"
    Copy-Item -LiteralPath (Join-Path $setupOut 'DegenHub.Setup.exe') -Destination $installer
    # The setup EXE checks that it starts and that its embedded package matches the ZIP, without installing anything.
    $check = Start-Process -FilePath $installer -ArgumentList '--smoke-test',"`"$zip`"" -PassThru -WindowStyle Hidden
    if (-not $check.WaitForExit(60000)) { $check.Kill($true); throw 'Setup smoke test timed out after 60 seconds.' }
    if ($check.ExitCode -ne 0) { throw 'Setup smoke test failed: the embedded package is missing or does not match the ZIP.' }
    $locks = @(Get-ChildItem -LiteralPath src -Recurse -Filter packages.win-x64.lock.json | ForEach-Object {
        @{path=[IO.Path]::GetRelativePath($root,$_.FullName);lock=(Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json)}
    })
    $locks | ConvertTo-Json -Depth 50 | Set-Content (Join-Path $output 'publish-locks.json') -Encoding utf8
    $names = @("DegenHub-$Version-win-x64.zip","DegenHub-Setup-$Version-x64.exe",'publish-locks.json')
    $sums = foreach ($name in $names) { (Get-FileHash -LiteralPath (Join-Path $output $name) -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $name }
    $sums | Set-Content (Join-Path $output 'SHA256SUMS.txt') -Encoding ascii
    Write-Output "Packaged unsigned DegenHub beta $Version. Setup was smoke-tested only; nothing was installed."
} finally { Pop-Location }
