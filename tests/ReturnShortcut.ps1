# Exercise both compiled copies against a disposable desktop. No setup UI or profile changes.
$ErrorActionPreference='Stop'
$out=Join-Path (Split-Path -Parent $PSScriptRoot) 'out'
$dir=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N')))
$shell=New-Object -ComObject WScript.Shell
$exe=Join-Path $out 'build\DeckMod.exe'
foreach($binary in "$out\Unofficial-Setup.exe",$exe){
    $asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($binary))
    $shared=$asm.GetType('Sonus.ReturnShortcut',$true)
    $ensure=$shared.GetMethod('Ensure',[Reflection.BindingFlags]'Static,NonPublic')
    $name=$shared.GetField('Name',[Reflection.BindingFlags]'Static,NonPublic').GetRawConstantValue()
    if($name -ne 'Return to Session Deck'){throw 'Check the shared desktop name'}
    $path=Join-Path $dir.FullName "$name.lnk"
    $old=Join-Path $dir.FullName "$name Beta 1.lnk"
    $link=$shell.CreateShortcut($old)
    $link.TargetPath=Join-Path $dir.FullName 'SessionDeck-Beta1\build\SonusDeck.exe'
    $link.Arguments='--workstation --return'
    $link.Save()
    $ensure.Invoke($null,[string[]]@($dir.FullName,$dir.FullName,$dir.FullName,$exe))
    $link=$shell.CreateShortcut($path)
    if((Test-Path -LiteralPath $old) -or $link.TargetPath -ne $exe -or $link.Arguments -ne '--workstation --return'){throw 'Return shortcut mismatch'}
}
[IO.File]::Delete($path)
[IO.Directory]::Delete($dir.FullName)
Write-Output 'PASS shared return shortcut in launcher and installer'
