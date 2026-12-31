# Prints the synthetic metafiles (powerpoint/synth_wmf.py, synth_emf.py; run them in a folder with files/ and meta.json, copy meta.json of each to meta.json / meta_emf.json) to the XPS Document Writer: ./xps-writer-synthetic.ps1, then python xps_writer_strokes.py. Box sizes are in hundredths of an inch (the page unit of a printer Graphics).
Add-Type -AssemblyName System.Drawing
$meta = @{}
foreach ($j in 'meta.json','meta_emf.json') { (Get-Content $j -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $meta[$_.Name] = $_.Value.box } }
New-Item -ItemType Directory -Force out | Out-Null
foreach ($f in Get-ChildItem files) {
    $k = [IO.Path]::GetFileNameWithoutExtension($f.Name); $box = $meta[$k]
    $dest = Join-Path (Resolve-Path out) ($f.Name + '.xps'); Remove-Item $dest -ErrorAction SilentlyContinue
    $mf = New-Object System.Drawing.Imaging.Metafile($f.FullName)
    $pd = New-Object System.Drawing.Printing.PrintDocument
    $pd.PrinterSettings.PrinterName = 'Microsoft XPS Document Writer'; $pd.PrinterSettings.PrintToFile = $true; $pd.PrinterSettings.PrintFileName = $dest
    $pd.PrintController = New-Object System.Drawing.Printing.StandardPrintController
    $w = [int]$box[0]; $h = [int]$box[1]
    $pd.add_PrintPage({ param($s,$e) $e.Graphics.DrawImage($mf, 50, 50, $w, $h); $e.HasMorePages = $false }.GetNewClosure())
    $pd.Print(); $mf.Dispose()
}
