$ErrorActionPreference='Stop'
$out=Join-Path (Split-Path -Parent $PSScriptRoot) 'out'
$exe=Join-Path $out 'build\DeckMod.exe'
$scratch=New-Item -ItemType Directory -Path (Join-Path ($out,[IO.Path]::GetTempPath() | Sort-Object Length | Select-Object -First 1) ([guid]::NewGuid().ToString('N').Substring(0,7)))
foreach($test in 'handheld','sample-lab','discovery'){
    $report=Join-Path $scratch.FullName "$test.txt"
    $process=Start-Process -FilePath $exe -ArgumentList "--test-$test ""$report""" -WindowStyle Hidden -PassThru -Wait
    if($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $report) -or (Get-Item -LiteralPath $report).Length -eq 0){throw "$test failed. Inspect $scratch"}
    if($test -eq 'sample-lab'){
        if(!(Select-String -LiteralPath $report -SimpleMatch 'PASS new preferences')){throw 'Missing first-run test'}
        Write-Output "PASS sample-lab including fresh preferences and empty SQLite library"
    }else{Write-Output "PASS $test"}
}
$setup=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$out\Unofficial-Setup.exe"))
$paths=$setup.GetType('Setup').GetField('Files','Static,NonPublic').GetValue($null)
if($paths.Count -ne 15 -or $setup.GetManifestResourceNames().Count -ne 15){throw 'Unexpected payload count'}
for($i=0;$i -lt $paths.Count;$i++){
    $stream=$setup.GetManifestResourceStream("Part$i")
    try{
        if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath (Join-Path $out $paths[$i])).Hash){throw "Part $i differs"}
    }finally{$stream.Dispose()}
}
Write-Output 'PASS 15 community installer resources. Setup was not run.'

& powershell.exe -NoProfile -NonInteractive -File "$PSScriptRoot\ReturnShortcut.ps1"
if($LASTEXITCODE){throw "Return shortcut tests failed"}
