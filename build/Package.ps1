#Requires -Version 7.0
# Package a tested release build. Never archive the working tree or user data.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$out=Join-Path $PSScriptRoot '..\out'
$setup=Join-Path $out 'Unofficial-Setup.exe'
$dist=Join-Path $out 'dist'
$zip=Join-Path $dist 'DeckMod-x64.zip'
if(Test-Path -LiteralPath $dist){throw 'Move the previous out/dist directory before packaging again.'}
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($setup))
$files=$assembly.GetType('Setup').GetField('Files','Static,NonPublic').GetValue($null)
if($files.Count -ne 15 -or $assembly.GetManifestResourceNames().Count -ne $files.Count){throw 'Unexpected installer payload'}
$null=New-Item -ItemType Directory -Path $dist
$archive=[IO.Compression.ZipFile]::Open($zip,'Create')
try {
    for($i=0;$i -lt $files.Count;$i++){
        $name=$files[$i].Replace('\','/')
        if($name -notmatch '^(build/|config/|docs/)?[A-Za-z0-9_-]+\.(exe|json|html|md|txt)$'){throw "Invalid entry $name"}
        $source=$assembly.GetManifestResourceStream("Part$i")
        $dest=$archive.CreateEntry($name).Open()
        try {$source.CopyTo($dest)} finally {$source.Dispose(); $dest.Dispose()}
    }
} finally {$archive.Dispose()}
$archive=[IO.Compression.ZipFile]::OpenRead($zip)
try {
    if($archive.Entries.Count -ne $files.Count){throw 'Incomplete ZIP'}
    foreach($file in $files){
        $stream=$archive.GetEntry($file.Replace('\','/')).Open()
        try {
            if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath (Join-Path $out $file)).Hash){
                throw "ZIP differs from $file. Rebuild before distributing."
            }
        } finally {$stream.Dispose()}
    }
} finally {$archive.Dispose()}
Copy-Item -LiteralPath $setup -Destination $dist
$sums=Get-FileHash -LiteralPath $zip,(Join-Path $dist 'Unofficial-Setup.exe') -Algorithm SHA256 |
    ForEach-Object {"$($_.Hash)  $(Split-Path -Leaf $_.Path)"}
$sums | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
$sums
Write-Output 'PASS 15 ZIP entries match the build and contain only the installer payload.'
