<#
.SYNOPSIS
  Prints metafiles to "Microsoft XPS Document Writer": the XPS that Windows itself makes of a metafile (the closest oracle of the Gdi profile).
.DESCRIPTION
  Unattended: PrintDocument with PrintToFile and a file name, no dialog. Each metafile is drawn with Graphics.DrawImage into a box of -Box points
  (default 300 x 300 at 100,100 on the default page), so the XPS can be compared with what XpsPackage.FromMetafile makes of the same file with the same box.
  The output is the converter's own vector translation (MXDC): paths, strokes, clips and image brushes; its handling of pens, hairlines, clips and raster
  operations is what the Gdi profile is measured against. Windows only; the writer is an optional Windows feature (present on this machine: checked 2026-12-23).
.EXAMPLE
  ./xps-writer-oracle.ps1 -Corpus ..\..\test\corpus-metafile -Out $env:TEMP\mf-xpsw -Filter zint
#>
param(
    [string]$Corpus = (Join-Path $PSScriptRoot '..\..\test\corpus-metafile'),
    [Parameter(Mandatory)][string]$Out,
    [string]$Filter = '',
    [int]$Box = 300
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
$rows = Import-Csv (Join-Path $Corpus 'manifest.tsv') -Delimiter "`t" | Where-Object { $Filter -eq '' -or $_.file -like "*$Filter*" -or $_.group -like "*$Filter*" }
$failed = 0
foreach ($row in $rows) {
    $src = Join-Path $Corpus ('files\' + $row.file)
    $dest = Join-Path $Out ($row.file + '.xps')
    if (Test-Path $dest) { continue }
    try {
        $mf = New-Object System.Drawing.Imaging.Metafile($src)
        $pd = New-Object System.Drawing.Printing.PrintDocument
        $pd.PrinterSettings.PrinterName = 'Microsoft XPS Document Writer'
        $pd.PrinterSettings.PrintToFile = $true
        $pd.PrinterSettings.PrintFileName = $dest
        $pd.PrintController = New-Object System.Drawing.Printing.StandardPrintController
        $size = $Box
        $pd.add_PrintPage({ param($s, $e) $e.Graphics.DrawImage($mf, 100, 100, $size, $size); $e.HasMorePages = $false }.GetNewClosure())
        $pd.Print()
        $mf.Dispose()
    } catch {
        $failed++
        Write-Warning "$($row.file): $($_.Exception.Message)"
    }
}
"printed $($rows.Count - $failed) of $($rows.Count) to $Out"
