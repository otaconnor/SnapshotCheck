# Builds, tests and publishes the version set in SnapshotCheck.csproj.
# Players' installers read repo.json, either from the latest release or from the main branch. On main it is pushed last,
# once the download exists.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$env:PATH += ";$env:ProgramFiles\dotnet;$env:ProgramFiles\Git\cmd;$env:ProgramFiles\GitHub CLI"

function Assert-Success($step) { if ($LASTEXITCODE -ne 0) { throw "$step failed" } }

if (git status --porcelain) { throw 'Commit your changes first.' }
if ((git branch --show-current) -ne 'main') { throw 'Switch to main first.' }

dotnet build SnapshotCheck/SnapshotCheck -c Release --nologo -v q
Assert-Success 'Build'
dotnet run --project SnapshotCheck/SnapshotCheck.Tests
Assert-Success 'Tests'

$package = 'SnapshotCheck/SnapshotCheck/bin/Release/SnapshotCheck'
$manifest = Get-Content "$package/SnapshotCheck.json" -Raw -Encoding utf8 | ConvertFrom-Json
$tag = "v$($manifest.AssemblyVersion)"

$link = "$($manifest.RepoUrl)/releases/download/$tag/latest.zip"
foreach ($name in 'DownloadLinkInstall', 'DownloadLinkUpdate', 'DownloadLinkTesting') {
    $manifest | Add-Member $name $link
}
$manifest | Add-Member LastUpdate ([DateTimeOffset]::UtcNow.ToUnixTimeSeconds())
# Kept in the build folder until the release exists, so a failed release leaves nothing to clean up.
$listing = "$PSScriptRoot/$package/repo.json"
[IO.File]::WriteAllText($listing, (ConvertTo-Json -InputObject @($manifest) -Depth 5) + "`n")

git push -u origin main
Assert-Success 'Push'
gh release create $tag "$package/latest.zip" $listing --target (git rev-parse HEAD) --title "Will it Kill? - Snapshot Checker $tag" --generate-notes
Assert-Success 'Release'

Copy-Item $listing repo.json
git add repo.json
git commit -m "List $tag in the plugin repository"
Assert-Success 'Commit'
git push
Assert-Success 'Push'
