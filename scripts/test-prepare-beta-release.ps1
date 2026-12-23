# Isolated release orchestration tests. No game, GitHub access or build needed.
$ErrorActionPreference = 'Stop'
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('gk-beta-test-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$fixture/scripts", "$fixture/External/GraveyardKeeperData", "$fixture/game", "$fixture/out" -Force | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot/prepare-beta-release.ps1" -Destination "$fixture/scripts"
'{"data_version":14}' | Set-Content "$fixture/External/GraveyardKeeperData/manifest.json"
'test DLL bytes' | Set-Content "$fixture/out/GraveyardKeepelago.dll"
$global:releaseFixtureDll = "$fixture/out/GraveyardKeepelago.dll"
@'
$global:releaseCalls.Add('package')
if ($global:releaseCase -eq 'package fails') { throw 'Packaging failed' }
$global:LASTEXITCODE = 0
Write-Output "Single-DLL release: $global:releaseFixtureDll"
'@ | Set-Content "$fixture/scripts/package-client.ps1"
@'
$global:releaseCalls.Add('smoke')
if ($global:releaseCase -eq 'smoke fails') { throw 'Standalone DLL verification failed' }
$global:LASTEXITCODE = 0
'@ | Set-Content "$fixture/scripts/verify-single-dll.ps1"

function global:git {
    $global:LASTEXITCODE = 0
    if ($args[0] -eq 'status') {
        if ($global:releaseCase -eq 'dirty tree') { ' M Plugin.cs' }
    } elseif ($args[0] -eq '-C') {
        'data-commit'
    } elseif ("$($args[1])".StartsWith('refs/tags/') -and $global:releaseCase -eq 'wrong tag') {
        'other-commit'
    } else {
        'release-commit'
    }
}
function global:dotnet {
    $global:releaseCalls.Add('test')
    $global:LASTEXITCODE = if ($global:releaseCase -eq 'tests fail') { 1 } else { 0 }
}
function global:python {
    $global:releaseCalls.Add('notes')
    $global:LASTEXITCODE = if ($global:releaseCase -eq 'notes fail') { 1 } else { 0 }
    $position = [Array]::IndexOf($args, '--output')
    'Generated player-facing release notes.' | Set-Content -LiteralPath $args[$position + 1]
}
function global:gh {
    $operation = "$($args[0]) $($args[1])"
    $global:releaseCalls.Add($operation)
    $global:LASTEXITCODE = if ($operation -eq 'release create' -and $global:releaseCase -eq 'existing release') { 1 } else { 0 }
    if ('--clobber' -in $args) { throw 'Release assets must never be overwritten.' }
    if ($operation -eq 'release upload' -and @($args | Where-Object { "$_" -like '*build-info.json' }).Count) {
        throw 'build-info.json must not be a release asset.'
    }
    if ($operation -eq 'release create') {
        if ('--notes-file' -notin $args -or '--notes' -in $args) { throw 'Use the generated release notes.' }
        if (('--prerelease' -in $args) -ne ($global:releaseCase -ne 'stable success')) {
            throw 'Prerelease flag does not match the tag.'
        }
    }
}

$cases = @(
    @{ Name = 'dirty tree'; Calls = ''; Error = 'Commit or stash' },
    @{ Name = 'wrong tag'; Calls = ''; Error = 'HEAD must be' },
    @{ Name = 'notes fail'; Calls = 'notes'; Error = 'Release notes generation failed' },
    @{ Name = 'tests fail'; Calls = 'notes,test'; Error = 'Client tests failed' },
    @{ Name = 'package fails'; Calls = 'notes,test,package'; Error = 'Packaging failed' },
    @{ Name = 'smoke fails'; Calls = 'notes,test,package,smoke'; Error = 'Standalone DLL verification failed' },
    @{ Name = 'existing release'; Calls = 'notes,test,package,smoke,release create'; Error = 'Draft creation failed' },
    @{ Name = 'success'; Calls = 'notes,test,package,smoke,release create,release upload'; Error = '' },
    @{ Name = 'stable success'; Calls = 'notes,test,package,smoke,release create,release upload'; Error = '' }
)
try {
    foreach ($case in $cases) {
        $global:releaseCase = $case.Name
        $global:releaseCalls = [Collections.Generic.List[string]]::new()
        $failure = ''
        $tag = if ($case.Name -eq 'stable success') { 'v0.0.1' } else { 'v0.0.1-beta.1' }
        try {
            & "$fixture/scripts/prepare-beta-release.ps1" -GameDirectory "$fixture/game" -Tag $tag | Out-Null
        } catch {
            $failure = $_.Exception.Message
        }
        if (($global:releaseCalls -join ',') -ne $case.Calls) {
            throw "Unexpected operation order for '$($case.Name)': $($global:releaseCalls -join ',')"
        }
        if (($case.Error -and !$failure.StartsWith($case.Error)) -or (!$case.Error -and $failure)) {
            throw "Unexpected result for '$($case.Name)': $failure"
        }
        if ($case.Name -in @('success', 'stable success')) {
            $info = Get-Content "$fixture/out/build-info.json" -Raw | ConvertFrom-Json
            $hash = (Get-FileHash $global:releaseFixtureDll -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($info.tag -ne $tag -or $info.commit -ne 'release-commit' -or
                $info.shared_data_commit -ne 'data-commit' -or $info.data_version -ne 14 -or $info.sha256 -ne $hash) {
                throw 'Build info did not record the tested build and data.'
            }
        }
        Write-Output "PASS: $($case.Name)"
    }
    Write-Output "$($cases.Count) release orchestration tests passed."
} finally {
    $resolvedFixture = [IO.Path]::GetFullPath($fixture)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if (!$resolvedFixture.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        (Split-Path $resolvedFixture -Leaf) -notlike 'gk-beta-test-*') {
        throw "Refusing to delete unexpected test directory: $resolvedFixture"
    }
    Remove-Item -LiteralPath $resolvedFixture -Recurse -Force
}
