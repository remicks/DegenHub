param([ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-beta\.[1-9][0-9]*)?$')][string]$Version = '0.1.2-beta.1',
  [ValidateSet('beta','stable')][string]$Channel = 'beta')
$ErrorActionPreference = 'Stop'
$priorHook = $env:DISCORD_WEBHOOK_URL
$priorSummary = $env:GITHUB_STEP_SUMMARY
$env:DISCORD_WEBHOOK_URL = 'https://discord.com/api/webhooks/123456789012345678/test_token_for_fixture'
$env:GITHUB_STEP_SUMMARY = ''
$global:DegenHubTestPosts = 0
$global:DegenHubTestPayload = $null
$global:DegenHubTestDraft = $false
$global:DegenHubTestMissing = $false
$tag = 'v' + $Version
$global:DegenHubTestRelease = [pscustomobject]@{
  draft=$false; prerelease=($Channel -eq "beta"); tag_name=$tag
  html_url="https://github.com/remicks/DegenHub/releases/tag/$tag"
  published_at='2026-12-02T00:00:00Z'
  assets=@(
    [pscustomobject]@{name="DegenHub-Setup-$Version-x64.exe";state='uploaded';size=100;browser_download_url="https://github.com/remicks/DegenHub/releases/download/$tag/DegenHub-Setup-$Version-x64.exe"},
    [pscustomobject]@{name="DegenHub-$Version-win-x64.zip";state='uploaded';size=100;browser_download_url="https://github.com/remicks/DegenHub/releases/download/$tag/DegenHub-$Version-win-x64.zip"},
    [pscustomobject]@{name='SHA256SUMS.txt';state='uploaded';size=100;browser_download_url="https://github.com/remicks/DegenHub/releases/download/$tag/SHA256SUMS.txt"},
    [pscustomobject]@{name='update-manifest.json';state='uploaded';size=100;browser_download_url="https://github.com/remicks/DegenHub/releases/download/$tag/update-manifest.json"},
    [pscustomobject]@{name='update-manifest.sig.json';state='uploaded';size=100;browser_download_url="https://github.com/remicks/DegenHub/releases/download/$tag/update-manifest.sig.json"}
  )
}
function Invoke-RestMethod {
  param([Uri]$Uri,[string]$Method,$Headers,[int]$MaximumRedirection,[int]$TimeoutSec,[string]$ContentType,$Body)
  if ($MaximumRedirection -ne 0) { throw 'Redirect protection missing.' }
  if ($Method -eq 'Get' -and $Uri.AbsoluteUri -eq ('https://api.github.com/repos/remicks/DegenHub/releases/tags/' + $global:DegenHubTestRelease.tag_name)) {
    $copy = $global:DegenHubTestRelease | ConvertTo-Json -Depth 8 | ConvertFrom-Json
    $copy.draft = $global:DegenHubTestDraft
    if ($global:DegenHubTestMissing) { $copy.assets = @() }
    return $copy
  }
  if ($Method -eq 'Post' -and $Uri.Host -eq 'discord.com' -and $Uri.Query -eq '?wait=true') {
    $global:DegenHubTestPosts++
    $global:DegenHubTestPayload = [Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
    return [pscustomobject]@{id='111111111111111111';channel_id='222222222222222222'}
  }
  throw 'Unexpected mock endpoint. Real networking is forbidden in announcement tests.'
}
$notes = Join-Path ([IO.Path]::GetTempPath()) ('DegenHub-Announcement-'+[guid]::NewGuid().ToString('N')+'.md')
try {
  @('- First change. Extra sentence.', '- Second @everyone change.', '- Third change.', '- Fourth change.') | Set-Content -LiteralPath $notes
  & (Join-Path $PSScriptRoot 'Announce-Release.ps1') -Tag $tag -Repository remicks/DegenHub -NotesPath $notes
  if ($global:DegenHubTestPosts -ne 1 -or $global:DegenHubTestPayload.allowed_mentions.parse.Count -ne 0 -or $global:DegenHubTestPayload.allowed_mentions.users.Count -ne 0 -or $global:DegenHubTestPayload.allowed_mentions.roles.Count -ne 0) { throw 'Mention safeguard failed.' }
  $embed = $global:DegenHubTestPayload.embeds[0]
  $heading = if ($Channel -eq "beta") { "Unsigned beta" } else { "New release" }
  if ($embed.title -notmatch 'DegenHub' -or $embed.description -notmatch $heading -or ([regex]::Matches($embed.description,'• ')).Count -ne 3 -or $embed.description.Contains('@everyone') -or $embed.description.Contains('Fourth change') -or $embed.footer.text -notmatch 'Bad Decisions. Great Software.') { throw 'Summary format failed.' }
  $global:DegenHubTestDraft = $true; $blocked = $false
  try { & (Join-Path $PSScriptRoot 'Announce-Release.ps1') -Tag $tag -Repository remicks/DegenHub -NotesPath $notes } catch { $blocked = $true }
  if (-not $blocked -or $global:DegenHubTestPosts -ne 1) { throw 'Draft announcement was not blocked.' }
  $global:DegenHubTestDraft = $false; $global:DegenHubTestMissing = $true; $blocked = $false
  try { & (Join-Path $PSScriptRoot 'Announce-Release.ps1') -Tag $tag -Repository remicks/DegenHub -NotesPath $notes } catch { $blocked = $true }
  if (-not $blocked -or $global:DegenHubTestPosts -ne 1) { throw 'Incomplete release announcement was not blocked.' }
  Write-Output 'PASS: announcement summary, mention controls, draft/incomplete-upload rejection and delivery acknowledgement (mocked; no message sent).'
} finally {
  Remove-Item -LiteralPath $notes -ErrorAction SilentlyContinue
  $env:DISCORD_WEBHOOK_URL = $priorHook; $env:GITHUB_STEP_SUMMARY = $priorSummary
  Remove-Variable -Scope Global -Name DegenHubTestPosts,DegenHubTestPayload,DegenHubTestDraft,DegenHubTestMissing,DegenHubTestRelease -ErrorAction SilentlyContinue
}
