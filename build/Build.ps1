[CmdletBinding()]
param([string]$Cache=(Join-Path $PSScriptRoot '..\.cache'),[switch]$DebugSymbols)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'out'
$bin=Join-Path $out 'build'
$work=Join-Path $out ([guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Force -Path $work,$bin,"$out\config","$out\docs"
$Cache=[IO.Path]::GetFullPath($Cache)
Add-Type -AssemblyName System.IO.Compression.FileSystem
# Extract fresh inputs from hash-verified archives on every build.
foreach($pkg in (Get-Content "$PSScriptRoot\manifest.json" -Raw | ConvertFrom-Json)){
    $archive=& "$PSScriptRoot\Fetch.ps1" -Cache $Cache -Id $pkg.Id
    [IO.Compression.ZipFile]::ExtractToDirectory($archive,(Join-Path $work $pkg.Id))
}
$csc="$work\roslyn\tasks\net472\csc.exe"
$ref="$work\net48-reference\build\.NETFramework\v4.8"
$references=@('mscorlib','System','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions','System.IO.Compression','Microsoft.CSharp','Facades\netstandard') |
    ForEach-Object {"/reference:$ref\$_.dll"}
$flags=@('/nologo','/noconfig','/nostdlib+','/target:winexe','/platform:x64','/optimize+','/deterministic+',"/pathmap:$root=/_/community")
if($DebugSymbols){$flags+=@('/debug:portable','/optimize-')}
$audio=@()
foreach($line in Get-Content "$root\config\audio\Hashes.txt"){
    if(!$line.EndsWith('.dll')){continue}
    $expected,$file=$line -split '  '
    $name=[IO.Path]::GetFileNameWithoutExtension($file)
    $tfm=if($name -eq 'Microsoft.Win32.Registry'){'net461'}else{'netstandard2.0'}
    $dep="$work\$name\lib\$tfm\$file"
    if((Get-FileHash -LiteralPath $dep).Hash -ne $expected){throw "Digest mismatch for $file"}
    $audio+=@("/reference:$dep","/resource:$dep,$file")
}
$audio+=@("/resource:$root\Microsoft-LICENSE.txt,Microsoft.LICENSE.txt","/resource:$root\NAudio-LICENSE.txt,NAudio.LICENSE.txt")
$source=@(Get-ChildItem "$root\src" -File -Filter '*.cs'|Sort-Object Name|ForEach-Object FullName)
& $csc @flags "/out:$bin\DeckMod.exe" "/win32manifest:$root\config\SonusDeck.manifest" @references @audio @source
if($LASTEXITCODE){throw 'Launcher compilation failed'}
Copy-Item "$root\config\applications.json","$root\config\software-catalog.json" "$out\config"
Copy-Item "$root\docs\Guide.html","$root\NAudio-LICENSE.txt","$root\Microsoft-LICENSE.txt","$root\Microsoft-Package-Notices.txt","$PSScriptRoot\ModPackage.txt" $out
Copy-Item "$root\LICENSE" "$out\LICENSE.txt"
$files=@('build\DeckMod.exe','Guide.html','config\applications.json','config\software-catalog.json','NAudio-LICENSE.txt','Microsoft-LICENSE.txt')
foreach($topic in 'AUDIO','AUDIO-MIDI','CONTROLLERS','PORTABLE-MUSIC','FIRMWARE-LIBRARY','RECOVERY'){
    $files+="docs\$topic.md"
    Copy-Item "$root\docs\Help.md" "$out\docs\$topic.md"
}
$files+=@('Microsoft-Package-Notices.txt','LICENSE.txt','ModPackage.txt')
$resources=for($i=0;$i -lt $files.Count;$i++){"/resource:$out\$($files[$i]),Part$i"}
& $csc @flags "/out:$out\Unofficial-Setup.exe" @references @resources "$PSScriptRoot\Setup.cs" "$root\src\ReturnShortcut.cs"
if($LASTEXITCODE){throw 'Setup compilation failed'}
Get-FileHash "$bin\DeckMod.exe","$out\Unofficial-Setup.exe" | ForEach-Object {"$($_.Hash)  $(Split-Path -Leaf $_.Path)"}
# Remove only this build's temporary tool and reference files.
if((Split-Path -Parent $work) -eq $out -and (Split-Path -Leaf $work) -match '^[a-f0-9]{32}$'){
    Remove-Item -LiteralPath $work -Recurse -Force
}
