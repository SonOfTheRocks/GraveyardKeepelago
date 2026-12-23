[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$GameDirectory,
    [Parameter(Mandatory = $true)][string]$Tag,
    [string]$Python = 'python'
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$githubRepository = 'SonOfTheRocks/GraveyardKeepelago'
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
Get-Command gh -ErrorAction Stop | Out-Null
Get-Command $Python -ErrorAction Stop | Out-Null

Push-Location $repository
try {
    $changes = git status --porcelain --untracked-files=normal
    if ($LASTEXITCODE -ne 0) { throw 'Could not inspect the working tree and submodule.' }
    if ($changes) { throw 'Commit or stash local changes, including shared data, before preparing a release.' }
    $commit = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Could not resolve HEAD.' }
    $tagCommit = git rev-parse "refs/tags/${tag}^{commit}"
    if ($LASTEXITCODE -ne 0 -or $tagCommit -ne $commit) { throw "HEAD must be the existing $tag tag." }
    $dataCommit = git -C External/GraveyardKeeperData rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Initialize the shared-data submodule first.' }
    $dataVersion = (Get-Content External/GraveyardKeeperData/manifest.json -Raw | ConvertFrom-Json).data_version
    if ($dataVersion -le 0) { throw 'Shared data must declare a positive version.' }

    $notesPath = Join-Path $repository 'out/release-notes.md'
    & $Python "$repository/.github/scripts/release_notes.py" --component client --tag $Tag --output $notesPath
    if ($LASTEXITCODE -ne 0) { throw 'Release notes generation failed; nothing was uploaded.' }

    # --verify-tag below also requires the tag to have been pushed to GitHub.
    dotnet test GraveyardKeepelago.Tests/GraveyardKeepelago.Tests.csproj --configuration Release "-p:GamePath=$game" '-p:PluginsPath='
    if ($LASTEXITCODE -ne 0) { throw 'Client tests failed; nothing was uploaded.' }
    $output = @(& "$PSScriptRoot/package-client.ps1" -GameDirectory $game)
    $output | Write-Output
    $result = @($output | Where-Object { "$_".StartsWith('Single-DLL release: ') })
    if ($result.Count -ne 1) { throw 'Packaging did not report exactly one standalone DLL.' }
    $dll = "$($result[0])".Substring('Single-DLL release: '.Length)
    & "$PSScriptRoot/verify-single-dll.ps1" -PluginPath $dll -GameDirectory $game
    if ($LASTEXITCODE -ne 0) { throw 'Standalone DLL verification failed; nothing was uploaded.' }

    $infoPath = Join-Path (Split-Path $dll -Parent) 'build-info.json'
    [ordered]@{
        tag = $tag
        commit = $commit
        shared_data_commit = $dataCommit
        data_version = $dataVersion
        sha256 = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash.ToLowerInvariant()
    } | ConvertTo-Json | Set-Content -LiteralPath $infoPath -Encoding utf8

    # Never overwrite existing assets or modify a published release.
    $releaseArguments = @('release', 'create', $Tag, '--repo', $githubRepository, '--verify-tag', '--draft',
        '--latest=false', '--title', "GraveyardKeepelago $Tag", '--notes-file', $notesPath)
    if ($Tag.Contains('-')) { $releaseArguments += '--prerelease' }
    gh @releaseArguments
    if ($LASTEXITCODE -ne 0) { throw 'Draft creation failed. Inspect any existing release before retrying; no assets were overwritten.' }
    # Keep build-info.json local; the hosted workflow verifies the DLL's embedded commit and data.
    gh release upload $Tag $dll --repo $githubRepository
    if ($LASTEXITCODE -ne 0) { throw 'Asset upload failed. Inspect the draft before retrying.' }
    Write-Output 'Draft uploaded. Wait for the release workflow, check the displayed data version, then review and publish.'
} finally {
    Pop-Location
}
