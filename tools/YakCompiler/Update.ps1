# User-facing text must use translation keys only, including English. Edit language resources first.
param([string]$Destination='D:\YAKCOMPILER\HEYYAK')
$ErrorActionPreference='Stop'
$msg=Get-Content -Raw -Encoding UTF8 -LiteralPath "$PSScriptRoot\en.json"|ConvertFrom-Json
$dest=[IO.Path]::GetFullPath($Destination)
$files=@('Portable.cs','en.json','Compile.ps1','Start.cmd','YakCompiler.settings.json','Update.ps1','Update.cmd')
$backup=Join-Path $dest ('Backups\'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[guid]::NewGuid().ToString('N').Substring(0,8))
foreach($file in $files){
 if(!(Test-Path -LiteralPath "$PSScriptRoot\$file" -PathType Leaf)){throw ($msg.invalid -f $file)}
}
$config=Get-Content -LiteralPath "$PSScriptRoot\YakCompiler.settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json
if(Test-Path -LiteralPath "$dest\YakCompiler.settings.json"){
 $config=Get-Content -LiteralPath "$dest\YakCompiler.settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json
 $config | Add-Member -NotePropertyName repository -NotePropertyValue 'MellowYAK/mellowyak' -Force
 $config | Add-Member -NotePropertyName branch -NotePropertyValue 'main' -Force
 if($config.output_format -notin @('zip','both','exe','folder')){
  $config | Add-Member -NotePropertyName output_format -NotePropertyValue 'zip' -Force
 }
}
New-Item -ItemType Directory -Path $backup -Force | Out-Null
foreach($file in $files){
 if(Test-Path -LiteralPath "$dest\$file" -PathType Leaf){Copy-Item -LiteralPath "$dest\$file" -Destination $backup}
}
Write-Host ($msg.backup -f $backup)
try{
 foreach($file in $files){
  if($file -eq 'YakCompiler.settings.json'){
   $config | ConvertTo-Json -Depth 50 | Set-Content -LiteralPath "$dest\$file" -Encoding UTF8
  }else{
   Copy-Item -LiteralPath "$PSScriptRoot\$file" -Destination "$dest\$file" -Force
   if((Get-FileHash -LiteralPath "$PSScriptRoot\$file").Hash -ne (Get-FileHash -LiteralPath "$dest\$file").Hash){throw $msg.checksum}
  }
 }
}catch{
 foreach($file in $files){
  if(Test-Path -LiteralPath "$backup\$file"){Copy-Item -LiteralPath "$backup\$file" -Destination $dest -Force}
 }
 throw
}
Write-Host ($msg.updated -f $dest)
