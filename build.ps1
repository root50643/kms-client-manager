[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '0.1.0',

    [switch]$KeepBuildOutput
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath($PSScriptRoot)
$solutionPath = Join-Path $projectRoot 'KmsClientManager.sln'
$fallbackDotnet = 'C:\Users\agent\.dotnet\dotnet.exe'
$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue

if ($null -ne $dotnetCommand) {
    $dotnet = $dotnetCommand.Source
}
elseif (Test-Path -LiteralPath $fallbackDotnet -PathType Leaf) {
    $dotnet = $fallbackDotnet
}
else {
    throw 'The .NET SDK was not found in PATH or at the supported fallback location.'
}

$projectRootItem = Get-Item -LiteralPath $projectRoot -Force
if (($projectRootItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
    throw "The project root must not be a reparse point: $projectRoot"
}

function Invoke-DotNet {
    param([Parameter(Mandatory = $true)][string[]]$Arguments)

    & $dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet failed with exit code $LASTEXITCODE."
    }
}

function Assert-SafeDeletionTree {
    param([Parameter(Mandatory = $true)][string]$Path)

    $resolved = [System.IO.Path]::GetFullPath($Path)
    $rootPrefix = $projectRoot + [System.IO.Path]::DirectorySeparatorChar
    if (-not $resolved.StartsWith($rootPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to inspect a deletion target outside the project: $resolved"
    }

    $ancestor = $resolved
    while (-not [string]::Equals($ancestor, $projectRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        if (Test-Path -LiteralPath $ancestor) {
            $ancestorItem = Get-Item -LiteralPath $ancestor -Force
            if (($ancestorItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Refusing to delete through a reparse point: $($ancestorItem.FullName)"
            }
        }

        $parent = [System.IO.Path]::GetDirectoryName($ancestor)
        if ([string]::IsNullOrEmpty($parent) -or [string]::Equals($parent, $ancestor, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to inspect an unresolved deletion target: $resolved"
        }

        $ancestor = $parent
    }

    if (-not (Test-Path -LiteralPath $resolved)) {
        return
    }

    $pending = [System.Collections.Generic.Queue[string]]::new()
    $pending.Enqueue($resolved)
    while ($pending.Count -gt 0) {
        $current = $pending.Dequeue()
        $item = Get-Item -LiteralPath $current -Force
        if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Refusing to delete a tree containing a reparse point: $($item.FullName)"
        }

        if (-not $item.PSIsContainer) {
            continue
        }

        foreach ($child in Get-ChildItem -LiteralPath $item.FullName -Force) {
            if (($child.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Refusing to delete a tree containing a reparse point: $($child.FullName)"
            }

            if ($child.PSIsContainer) {
                $pending.Enqueue($child.FullName)
            }
        }
    }
}

function Remove-SafeProjectTree {
    param([Parameter(Mandatory = $true)][string]$Path)

    $resolved = [System.IO.Path]::GetFullPath($Path)
    Assert-SafeDeletionTree -Path $resolved
    if (Test-Path -LiteralPath $resolved) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}

function Remove-BuildDirectories {
    foreach ($relativePath in @(
        'src\KmsClientManager\bin',
        'src\KmsClientManager\obj',
        'tests\KmsClientManager.Tests\bin',
        'tests\KmsClientManager.Tests\obj'
    )) {
        Remove-SafeProjectTree -Path (Join-Path $projectRoot $relativePath)
    }
}

function Assert-EnglishProjectText {
    $textFiles = @()
    foreach ($relativeRoot in @('src', 'tests', '.github')) {
        $scanRoot = Join-Path $projectRoot $relativeRoot
        if (Test-Path -LiteralPath $scanRoot) {
            $textFiles += Get-ChildItem -LiteralPath $scanRoot -File -Recurse |
                Where-Object { $_.Extension -in @('.cs', '.csproj', '.yml', '.yaml', '.md', '.xml') }
        }
    }

    foreach ($relativeFile in @('README.en.md', 'MAINTENANCE.en.md', 'SECURITY.md', 'CONTRIBUTING.md')) {
        $path = Join-Path $projectRoot $relativeFile
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $textFiles += Get-Item -LiteralPath $path
        }
    }

    $unexpected = @()
    foreach ($file in $textFiles | Sort-Object FullName -Unique) {
        $lineNumber = 0
        foreach ($line in [System.IO.File]::ReadLines($file.FullName)) {
            $lineNumber++
            if ($line -match '[\u3000-\u30ff\u3400-\u9fff\uac00-\ud7af]') {
                $unexpected += "{0}:{1}" -f $file.FullName, $lineNumber
            }
        }
    }

    if ($unexpected.Count -gt 0) {
        throw "Unexpected non-English CJK text was found:`n$($unexpected -join [Environment]::NewLine)"
    }
}

function Assert-RepositorySize {
    $excludedSegments = @('.git', 'bin', 'obj', 'dist', '.vs', 'TestResults')
    $sourceFiles = Get-ChildItem -LiteralPath $projectRoot -File -Recurse -Force | Where-Object {
        $relative = $_.FullName.Substring($projectRoot.Length).TrimStart('\', '/')
        $segments = $relative -split '[\\/]'
        -not ($segments | Where-Object { $_ -in $excludedSegments })
    }

    $sourceBytes = ($sourceFiles | Measure-Object -Property Length -Sum).Sum
    if ($null -eq $sourceBytes) {
        $sourceBytes = 0
    }

    if ($sourceBytes -ge 1MB) {
        throw "The clean source repository is $sourceBytes bytes; it must remain below 1 MB."
    }

    Write-Host "Source repository size: $sourceBytes bytes"
}

$versionParts = $Version.Split('.')
$fileVersion = '{0}.{1}.{2}.0' -f $versionParts[0], $versionParts[1], $versionParts[2]
$distDirectory = Join-Path $projectRoot 'dist'

Remove-SafeProjectTree -Path $distDirectory
New-Item -ItemType Directory -Path $distDirectory | Out-Null

$buildSucceeded = $false
try {
    Assert-EnglishProjectText

    Invoke-DotNet @(
        'restore', $solutionPath,
        '--locked-mode',
        '-p:NuGetAudit=true',
        '-p:NuGetAuditMode=all',
        '-warnaserror:NU1901,NU1902,NU1903,NU1904'
    )

    Invoke-DotNet @(
        'build', $solutionPath,
        '--configuration', 'Release',
        '--no-restore',
        '-p:Platform=x64',
        "-p:Version=$Version",
        "-p:FileVersion=$fileVersion"
    )

    $testExecutable = Join-Path $projectRoot 'tests\KmsClientManager.Tests\bin\x64\Release\net462\KmsClientManager.Tests.exe'
    if (-not (Test-Path -LiteralPath $testExecutable -PathType Leaf)) {
        throw "The test executable was not produced: $testExecutable"
    }

    & $testExecutable
    if ($LASTEXITCODE -ne 0) {
        throw "Tests failed with exit code $LASTEXITCODE."
    }

    $applicationExecutable = Join-Path $projectRoot 'src\KmsClientManager\bin\x64\Release\net462\KmsClientManager.exe'
    if (-not (Test-Path -LiteralPath $applicationExecutable -PathType Leaf)) {
        throw "The application executable was not produced: $applicationExecutable"
    }

    $versionInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($applicationExecutable)
    if (-not [string]::Equals($versionInfo.FileVersion, $fileVersion, [System.StringComparison]::Ordinal)) {
        throw "The EXE file version is $($versionInfo.FileVersion); expected $fileVersion."
    }

    $releaseExecutable = Join-Path $distDirectory 'KmsClientManager.exe'
    Copy-Item -LiteralPath $applicationExecutable -Destination $releaseExecutable

    $releaseFiles = @(Get-ChildItem -LiteralPath $distDirectory -File)
    if ($releaseFiles.Count -ne 1 -or $releaseFiles[0].Extension -ne '.exe') {
        throw 'The release directory must contain exactly one EXE.'
    }

    if ($releaseFiles[0].Length -gt 2MB) {
        throw "The release executable is $($releaseFiles[0].Length) bytes; the hard limit is 2 MB."
    }

    Assert-RepositorySize
    Write-Host "Release executable: $releaseExecutable"
    Write-Host "Release size: $($releaseFiles[0].Length) bytes"
    $buildSucceeded = $true
}
finally {
    if ($buildSucceeded -and -not $KeepBuildOutput) {
        Remove-BuildDirectories
    }
}
