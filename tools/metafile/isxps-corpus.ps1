<#
.SYNOPSIS
  Judges every .xps of a folder with isXPS.exe of the Windows SDK (the validator of the XPS standard) and lists the failures.
.EXAMPLE
  ./isxps-corpus.ps1 -Folder $env:TEMP\metafile-xps\xps [-Limit 50]
#>
param([Parameter(Mandatory)][string]$Folder, [int]$Limit = 0)
$ErrorActionPreference = 'Stop'
$exe = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Directory | Sort-Object Name -Descending | ForEach-Object { Join-Path $_.FullName 'x64\isxps.exe' } | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $exe) { Write-Host 'isxps.exe (Windows SDK) was not found.'; exit 2 }
$files = Get-ChildItem $Folder -Filter *.xps | Sort-Object Name
if ($Limit -gt 0) { $files = $files | Select-Object -First $Limit }
$bad = 0
foreach ($f in $files) {
    $text = & $exe '-t=XPS' "-f=$($f.FullName)" 2>&1 | Out-String
    if ($text -match 'PassRate:\s*\d+%\s*Pass:\s*(\d+)\s*Warn:\s*(\d+)\s*Fail:\s*(\d+)\s*Block:\s*(\d+)') {
        $fail = [int]$Matches[3] + [int]$Matches[4]
        if ($fail -gt 0 -or $text -notmatch 'Result: Pass') {
            $bad++
            Write-Host ("FAIL " + $f.Name)
            ($text -split "`n" | Where-Object { $_ -match '^\s*(Fail|Block):' } | Select-Object -First 3) | ForEach-Object { Write-Host ('    ' + $_.Trim()) }
        }
    } else { $bad++; Write-Host ("UNREADABLE " + $f.Name) }
}
Write-Host ("isXPS: {0} of {1} packages failed" -f $bad, $files.Count)
exit ([int]($bad -gt 0))
