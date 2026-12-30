[CmdletBinding()]
param([Parameter(Mandatory)][string]$Id,[Parameter(Mandatory)][string]$Cache)
$ErrorActionPreference='Stop'
$entry=Get-Content (Join-Path $PSScriptRoot 'manifest.json') -Raw|ConvertFrom-Json|Where-Object Id -eq $Id
if(!$entry -or $entry.SHA256 -notmatch '^[0-9a-fA-F]{64}$' -or $entry.Source -notmatch '^https://'){
    throw "No pinned HTTPS asset for $Id"
}
$null=New-Item -Type Directory -Path $Cache -Force
$target=Join-Path $Cache $entry.File
if(Test-Path -LiteralPath $target){
    if((Get-FileHash -LiteralPath $target).Hash -ne $entry.SHA256){throw "Cache digest differs for $Id"}
    return $target
}
$tmp=$target+'.'+[guid]::NewGuid().ToString('N')+'.partial'
try {
    [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing -Uri $entry.Source -OutFile $tmp -TimeoutSec 180
    if((Get-FileHash -LiteralPath $tmp).Hash -ne $entry.SHA256){throw "Publisher digest differs for $Id"}
    [IO.File]::Move($tmp,$target)
    $target
}finally{if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp}}
