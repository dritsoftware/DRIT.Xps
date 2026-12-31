<#
.SYNOPSIS
  Renders the corpus with our renderer, compares with MuPDF and checks (or updates) the ratchet baseline.

.DESCRIPTION
  1. builds the probe (tools/probes/Probe) and runs its `render` scenario: one PNG per page + manifest.tsv;
  2. runs compare.py: renders the same pages with MuPDF (PyMuPDF), writes the metrics report, and checks or updates the baseline.

  Two corpora: the committed one (test/corpus and test/corpus-real, baseline/rendering-baseline.tsv) and, when -ReviewCorpus (or the environment
  variable XPS_REVIEW_CORPUS) names a folder, the files of other producers that may not be redistributed (baseline/rendering-baseline-review.tsv;
  the files stay outside the repository, the numbers are committed).

.PARAMETER Update
  Rewrite the baseline with this run's numbers instead of checking against it (a deliberate act: review the diff of the tsv).
.PARAMETER Width
  Pixel width of every rendering (default 800).
.PARAMETER ReviewCorpus
  Folder with the review corpus (.xps/.oxps files).
.PARAMETER Out
  Folder for the images and reports (default: a temp folder).

.EXAMPLE
  ./run-baseline.ps1                          # check the committed corpus
  ./run-baseline.ps1 -ReviewCorpus D:\xps     # check both
  ./run-baseline.ps1 -Update                  # accept the current numbers
#>
param(
    [switch]$Update,
    [int]$Width = 800,
    [string]$ReviewCorpus = $env:XPS_REVIEW_CORPUS,
    [string]$Out = (Join-Path ([System.IO.Path]::GetTempPath()) 'xps-rendering')
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$probe = Join-Path $root 'tools\probes\Probe\Probe.csproj'
$probeDll = Join-Path $root 'tools\probes\Probe\bin\Release\net8.0\Probe.dll'
$compare = Join-Path $PSScriptRoot 'compare.py'
$baselines = Join-Path $PSScriptRoot 'baseline'

dotnet build $probe -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'the probe did not build' }

function Invoke-Corpus([string]$name, [string[]]$inputs, [string]$baseline) {
    $folder = Join-Path $Out $name
    if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
    dotnet $probeDll scn render $folder $Width @inputs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "render failed for $name" }

    $mode = if ($Update) { '--update' } else { '--check' }
    python -I $compare run --manifest (Join-Path $folder 'manifest.tsv') --width $Width --baseline $baseline --report (Join-Path $folder 'report.tsv') $mode | Out-Host
    return [int]$LASTEXITCODE
}

$status = Invoke-Corpus 'committed' @((Join-Path $root 'test\corpus'), (Join-Path $root 'test\corpus-real')) (Join-Path $baselines 'rendering-baseline.tsv')

if ($ReviewCorpus) {
    if (-not (Test-Path $ReviewCorpus)) { throw "The review corpus folder does not exist: $ReviewCorpus" }
    $review = Invoke-Corpus 'review' @($ReviewCorpus) (Join-Path $baselines 'rendering-baseline-review.tsv')
    if ($review -ne 0) { $status = $review }
}

exit $status
