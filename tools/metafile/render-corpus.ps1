<#
.SYNOPSIS
  Plays the metafile corpus with GDI+ and with DRIT.Drawing and computes the metrics (the ratchet against the committed baseline).
.DESCRIPTION
  Builds MetafileProbe, runs `render` (it restarts itself after a crash of the player: every crash is recorded as a failure of that file), then compare_render.py.
  Needs Python 3 with numpy and pillow, the .NET 8 SDK, Windows. The corpus is made by collect.py (never committed).
.EXAMPLE
  ./render-corpus.ps1            # check
  ./render-corpus.ps1 -Update    # accept the numbers as the new baseline
#>
param([switch]$Update, [int]$Width = 800, [string]$Out = (Join-Path ([System.IO.Path]::GetTempPath()) 'metafile-render'))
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
    dotnet $dll render $corpus $Out $Width | Out-Host
    if ($LASTEXITCODE -ne 3 -and -not (Test-Path (Join-Path $Out 'current.txt'))) { break }
}
$mode = if ($Update) { '--update' } else { '--check' }
python -I (Join-Path $PSScriptRoot 'compare_render.py') run --corpus $corpus --render $Out --baseline (Join-Path $PSScriptRoot 'baseline\render-baseline.tsv') $mode | Out-Host
exit $LASTEXITCODE
