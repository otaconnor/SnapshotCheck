# Builds, tests and publishes the version set in SnapshotCheck.csproj.
# Players' installers read repo.json, so it is pushed last, once the download exists.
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

git push -u origin main
Assert-Success 'Push'
gh release create $tag "$package/latest.zip" --target (git rev-parse HEAD) --title "Snapshot Check $tag" --generate-notes
Assert-Success 'Release'

$link = "$($manifest.RepoUrl)/releases/download/$tag/latest.zip"
foreach ($name in 'DownloadLinkInstall', 'DownloadLinkUpdate', 'DownloadLinkTesting') {
    $manifest | Add-Member $name $link
}
$manifest | Add-Member LastUpdate ([DateTimeOffset]::UtcNow.ToUnixTimeSeconds())
[IO.File]::WriteAllText("$PSScriptRoot/repo.json", (ConvertTo-Json -InputObject @($manifest) -Depth 5) + "`n")

git add repo.json
git commit -m "List $tag in the plugin repository"
Assert-Success 'Commit'
git push
Assert-Success 'Push'
