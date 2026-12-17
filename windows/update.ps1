<#
Brings this checkout up to date with microsoft/FreeHand and with the fork it was cloned from.

  update.ps1 -Check    prints how many commits are missing, and changes nothing but fetched refs
  update.ps1           updates the CLI and the desktop app

The merge, the Windows tests and the app build happen in a temporary worktree. The checkout, which the installed CLI
runs from, moves only once all of them pass: an upstream change can merge cleanly and still not run on Windows.
#>
param(
    [switch]$Check,
    [int]$WaitForPid,
    [string]$Relaunch,
    [string]$Upstream = 'https://github.com/microsoft/FreeHand.git'
)
$ErrorActionPreference = 'Stop'
$env:GIT_TERMINAL_PROMPT = '0'
$repo = Split-Path $PSScriptRoot
$dist = Join-Path $PSScriptRoot 'dist'
$sources = 'refs/freehand-update/upstream', 'refs/freehand-update/fork'

function Invoke-Tool([string]$Failure, [string]$Exe, [string[]]$Arguments) {
    & $Exe @Arguments
    if ($LASTEXITCODE) { throw $Failure }
}

function Update-Sources {
    Invoke-Tool 'Could not reach the Microsoft repository.' git @(
        '-C', $repo, 'fetch', '-q', '--no-tags', $Upstream, "+main:$($sources[0])")
    Invoke-Tool 'Could not reach the fork (origin).' git @(
        '-C', $repo, 'fetch', '-q', '--no-tags', 'origin', "+main:$($sources[1])")
}

function Get-MissingCount {
    [int](Invoke-Tool 'Could not compare versions.' git (
        @('-C', $repo, 'rev-list', '--count', '--no-merges') + $sources + @('--not', 'HEAD')))
}

function Update-Freehand {
    foreach ($tool in 'git', 'uv', 'dotnet') {
        if (!(Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool is not on PATH. See windows\README.md." }
    }
    if (git -C $repo status --porcelain --untracked-files=no) { throw "Commit or stash the changes in $repo first." }
    if (Get-Process freehand -ErrorAction SilentlyContinue) { throw 'Freehand is still running a task. Let it finish first.' }

    Update-Sources
    $missing = Get-MissingCount
    if (!$missing) { return 'Freehand is already up to date.' }

    $work = Join-Path ([IO.Path]::GetTempPath()) ('fh-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $tree = Join-Path $work 'src'
    $built = Join-Path $work 'dist'
    try {
        Invoke-Tool 'Could not create a temporary copy.' git @(
            '-C', $repo, '-c', 'core.longpaths=true', 'worktree', 'add', '-q', '--detach', $tree, 'HEAD')
        foreach ($source in $sources) {
            Invoke-Tool "The new version conflicts with this fork's Windows changes and has to be merged by hand." git @(
                '-C', $tree, '-c', 'user.name=Freehand updater', '-c', 'user.email=updater@localhost',
                '-c', 'commit.gpgsign=false', 'merge', '--no-edit', '-m', "Merge $source", $source)
        }
        Push-Location $tree
        try {
            Invoke-Tool 'The new version does not pass the Windows tests.' uv @(
                'run', '--isolated', '--extra', 'dev', 'pytest', '-q', 'tests/test_windows_cli.py')
        } finally { Pop-Location }
        Invoke-Tool 'The new desktop app does not build.' dotnet @(
            'publish', (Join-Path $tree 'windows/Freehand'), '-c', 'Release', '-o', $built, "-p:SourceCheckout=$repo",
            '--disable-build-servers')

        $before = git -C $repo rev-parse HEAD
        $after = git -C $tree rev-parse HEAD
        Invoke-Tool 'Could not move the checkout to the new version.' git @('-C', $repo, 'merge', '-q', '--ff-only', $after)
        try {
            Invoke-Tool 'Could not reinstall the CLI.' uv @('tool', 'install', '--force', '--editable', $repo)
            if (Test-Path $dist) { Move-Item $dist (Join-Path $work 'previous') }
            Move-Item $built $dist
        } catch {
            git -C $repo reset -q --keep $before
            if (!(Test-Path $dist) -and (Test-Path (Join-Path $work 'previous'))) {
                Move-Item (Join-Path $work 'previous') $dist
            }
            throw
        }
        "Updated with $missing changes."
    } finally {
        if (Test-Path $tree) { git -C $repo worktree remove --force $tree }
        Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
        git -C $repo worktree prune
    }
}

if ($Check) {
    Update-Sources
    Get-MissingCount
    exit
}

$failed = $false
try {
    if ($WaitForPid) { Wait-Process -Id $WaitForPid -ErrorAction SilentlyContinue }
    Update-Freehand
} catch {
    $failed = $true
    Write-Host "`nNot updated: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host 'The version you had is still installed.'
}
if ($Relaunch) {
    Start-Process $Relaunch
    if ($failed) { Read-Host 'Press Enter to close' }
}
exit [int]$failed
