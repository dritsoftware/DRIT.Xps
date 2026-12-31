<#
.SYNOPSIS
  Converts the metafile corpus to XPS and writes every page back as EMF and WMF, draws the originals and the results with DRIT.Drawing and checks the ratchet against the committed baseline.
.DESCRIPTION
  Builds MetafileProbe, runs `roundtrip` (it restarts itself after a crash or timeout: every one is recorded as a failure of that file), then compare_roundtrip.py.
  The corpus is made by collect.py (never committed). The reverse direction of xps-corpus.ps1.
.EXAMPLE
  ./roundtrip-corpus.ps1            # check
  ./roundtrip-corpus.ps1 -Update    # accept the numbers as the new baseline
#>
param([switch]$Update, [int]$Width = 800, [string]$Out = (Join-Path ([System.IO.Path]::GetTempPath()) 'metafile-roundtrip'))
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$corpus = Join-Path $root 'test\corpus-metafile'
if (-not (Test-Path (Join-Path $corpus 'manifest.tsv'))) { throw 'No corpus: run collect.py first (see README.md).' }
$project = Join-Path $PSScriptRoot 'MetafileProbe\MetafileProbe.csproj'
dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'the probe did not build' }
$dll = Join-Path $PSScriptRoot 'MetafileProbe\bin\Release\net8.0-windows\MetafileProbe.dll'
if (Test-Path $Out) { Remove-Item -Recurse -Force $Out }
New-Item -ItemType Directory -Force $Out | Out-Null
for ($attempt = 0; $attempt -lt 200; $attempt++) {
    dotnet $dll roundtrip $corpus $Out $Width | Out-Host
    if ($LASTEXITCODE -ne 3 -and -not (Test-Path (Join-Path $Out 'current.txt'))) { break }
}
$mode = if ($Update) { '--update' } else { '--check' }
python -I (Join-Path $PSScriptRoot 'compare_roundtrip.py') run --corpus $corpus --render $Out --baseline (Join-Path $PSScriptRoot 'baseline\roundtrip-baseline.tsv') $mode | Out-Host
exit $LASTEXITCODE
