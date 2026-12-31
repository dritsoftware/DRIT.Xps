<#
.SYNOPSIS
  Converts the metafile corpus to XPS and compares the rendered pages with what DRIT.Drawing draws of the same metafiles (the ratchet against the committed baseline).
.DESCRIPTION
  Builds MetafileProbe, runs `xps` (it restarts itself after a crash or timeout: every one is recorded as a failure of that file), then compare_xps.py.
  With -Isxps every package is also judged by isXPS.exe of the Windows SDK (isxps-corpus.ps1). The corpus is made by collect.py (never committed).
.EXAMPLE
  ./xps-corpus.ps1            # check
  ./xps-corpus.ps1 -Update    # accept the numbers as the new baseline
#>
param([switch]$Update, [switch]$Isxps, [int]$Width = 800, [string]$Out = (Join-Path ([System.IO.Path]::GetTempPath()) 'metafile-xps'))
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
    dotnet $dll xps $corpus $Out $Width | Out-Host
    if ($LASTEXITCODE -ne 3 -and -not (Test-Path (Join-Path $Out 'current.txt'))) { break }
}
$mode = if ($Update) { '--update' } else { '--check' }
python -I (Join-Path $PSScriptRoot 'compare_xps.py') run --corpus $corpus --render $Out --baseline (Join-Path $PSScriptRoot 'baseline\xps-baseline.tsv') $mode | Out-Host
$code = $LASTEXITCODE
if ($Isxps) { & (Join-Path $PSScriptRoot 'isxps-corpus.ps1') -Folder (Join-Path $Out 'xps') | Out-Host; if ($LASTEXITCODE -ne 0) { $code = 1 } }
exit $code
