# User-facing text must use translation keys only, including English. Edit language resources first.
# Packs the characters that come with the program into one file, which build.cmd puts inside HeyYak.exe.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$root=$PSScriptRoot;$out=Join-Path $root 'dist\characters.zip'
if(Test-Path -LiteralPath $out){Remove-Item -LiteralPath $out}
$zip=[IO.Compression.ZipFile]::Open($out,'Create')
try{
 foreach($file in (Get-ChildItem -LiteralPath (Join-Path $root 'characters') -Recurse -File | Sort-Object FullName)){
  $entry=$zip.CreateEntry($file.FullName.Substring($root.Length+1).Replace('\','/'),'NoCompression');$entry.LastWriteTime=[DateTimeOffset]'2026-01-01'
  $to=$entry.Open();try{$bytes=[IO.File]::ReadAllBytes($file.FullName);$to.Write($bytes,0,$bytes.Length)}finally{$to.Dispose()}
 }
}finally{$zip.Dispose()}
