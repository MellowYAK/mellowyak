# User-facing text must use translation keys only, including English. Edit language resources first.
param([switch]$BuildOnly,[ValidateSet('zip','exe','both','folder')][string]$Format)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$msg=Get-Content -Raw -Encoding UTF8 .\en.json | ConvertFrom-Json
$c=Get-Content -Raw -Encoding UTF8 .\YakCompiler.settings.json | ConvertFrom-Json
if($c.repository -ne 'MellowYAK/mellowyak' -or $c.branch -ne 'main'){throw $msg.error0}
$repo=$c.repository
$publish=$false
if(!$Format){$Format=if($c.output_format){$c.output_format}else{'zip'}}
if(!$BuildOnly){
 Write-Host ($msg.header -f $repo,$c.branch)
 $choice=(Read-Host $msg.menu).Trim()
 if($choice -eq 'q'){return}
 if($choice -notin @('','1','2')){throw $msg.invalidChoice}
 $publish=$choice -eq '2'
 $pick=(Read-Host ($msg.format -f $Format)).Trim()
 switch($pick){
  'z' {$Format='zip'}
  'e' {$Format='exe'}
  'b' {$Format='both'}
  'f' {$Format='folder'}
  '' {}
  default {throw $msg.invalidChoice}
 }
}
if($Format -notin @('zip','exe','both','folder')){throw $msg.invalidChoice}
if($publish -and $Format -eq 'folder'){throw $msg.folderOnly}
$id=[guid]::NewGuid().ToString('N')
$work=Join-Path $PSScriptRoot "work-$id"
$src="$work\src"
$stage="$work\out"
$app="$stage\HeyYak"
$py="$app\Python"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -ItemType Directory -Path $work | Out-Null
try {
 git clone --quiet --depth 1 --single-branch --branch main "https://github.com/$repo.git" $src
 if($LASTEXITCODE){throw $msg.error1}
 $sha=git -C $src rev-parse HEAD
 if($LASTEXITCODE -or $sha -notmatch '^[a-f0-9]{40}$'){throw $msg.error2}
 $version=(Get-Content -LiteralPath "$src\VERSION" -Raw).Trim()
 if($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.]+)?$'){throw $msg.error3}
 Write-Host ($msg.build -f $version,$sha)
 & "$src\build.cmd"
 if($LASTEXITCODE){throw $msg.error4}
 $root=Join-Path $PSScriptRoot "Builds\HeyYak-$version"
 $name="HeyYak-$version-win-x64"
 $dest=Join-Path $root ((Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+$sha.Substring(0,8)+'-'+$id.Substring(0,8))
 New-Item -ItemType Directory -Force -Path $py,$root | Out-Null
 foreach($file in @('HeyYak.exe','worker.py','runtime_yak.py','requirements.txt')){
  $base=if($file -eq 'requirements.txt'){$src}else{"$src\dist"}
  $item=Get-Item -LiteralPath "$base\$file"
  if(!$item.Length -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw ($msg.invalid -f $file)}
  Copy-Item -LiteralPath $item.FullName -Destination $app
 }
 "$version $sha" | Set-Content "$app\VERSION.txt" -Encoding Ascii
 Write-Host $msg.python
 [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
 $runtime="$work\python.zip"
 Invoke-WebRequest -UseBasicParsing -Uri 'https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip' -OutFile $runtime
 $signatureFile="$work\runtime.json"
 Invoke-WebRequest -UseBasicParsing -OutFile $signatureFile -Uri 'https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip.sigstore'
 $signature=Get-Content -LiteralPath $signatureFile -Raw -Encoding UTF8 | ConvertFrom-Json
 $digest=$signature.messageSignature.messageDigest
 $expected=[BitConverter]::ToString([Convert]::FromBase64String($digest.digest)).Replace('-','')
 if($digest.algorithm -ne 'SHA2_256' -or $expected -ne (Get-FileHash -LiteralPath $runtime -Algorithm SHA256).Hash){throw $msg.checksum}
 [IO.Compression.ZipFile]::ExtractToDirectory($runtime,$py)
 if(!(Test-Path -LiteralPath "$py\python312._pth")){throw $msg.runtime}
 @('python312.zip','.','Lib\site-packages','import site') | Set-Content "$py\python312._pth" -Encoding Ascii
 $pipArgs=@('-m','pip','--isolated','install','--disable-pip-version-check','--no-compile','--only-binary=:all:','--platform','win_amd64','--implementation','cp','--python-version','3.12','--abi','cp312','--target',"$py\Lib\site-packages",'-r',"$app\requirements.txt")
 if(Get-Command py.exe -ErrorAction SilentlyContinue){& py.exe -3 @pipArgs}
 elseif(Get-Command python.exe -ErrorAction SilentlyContinue){& python.exe @pipArgs}
 else{throw $msg.pip}
 if($LASTEXITCODE){throw $msg.pip}
 Push-Location $app
 try {
  & "$py\python.exe" -I -B -c "import sys;sys.path.insert(0,'.');import worker,runtime_yak,psutil,win32api;from PIL import Image;from pywinauto import Desktop"
  if($LASTEXITCODE){throw $msg.runtime}
 } finally {Pop-Location}
 $assets=@()
 if($Format -ne 'folder'){
  $zip="$stage\$name.zip"
  [IO.Compression.ZipFile]::CreateFromDirectory($app,$zip)
  $archive=[IO.Compression.ZipFile]::OpenRead($zip)
  try{
   foreach($required in @('HeyYak.exe','worker.py','runtime_yak.py','Python/python.exe','VERSION.txt')){
    if(!($archive.Entries | Where-Object {$_.FullName.Replace('\','/') -eq $required -and $_.Length -gt 0})){throw $msg.checksum}
   }
  } finally {$archive.Dispose()}
  if($Format -ne 'exe'){$assets+="$name.zip"}
  if($Format -in @('exe','both')){
   $exe="$stage\$name.exe"
   $compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
   & $compiler /nologo /target:winexe /platform:x64 /optimize+ "/out:$exe" /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll "/resource:$zip,package.zip" "/resource:$PSScriptRoot\en.json,en.json" "$PSScriptRoot\Portable.cs"
   if($LASTEXITCODE -or !(Test-Path -LiteralPath $exe)){throw $msg.single}
   $assets+="$name.exe"
   if($Format -eq 'exe'){Remove-Item -LiteralPath $zip;Remove-Item -LiteralPath $app -Recurse -Force}
  }
 }
 $hashFiles=if($assets.Count){$assets}else{@('HeyYak\HeyYak.exe','HeyYak\worker.py','HeyYak\runtime_yak.py','HeyYak\Python\python.exe')}
 $hashFiles | ForEach-Object {(Get-FileHash -LiteralPath "$stage\$_" -Algorithm SHA256).Hash+'  '+$_} | Set-Content "$stage\SHA256SUMS.txt" -Encoding Ascii
 "$version $sha" | Set-Content "$stage\VERSION.txt" -Encoding Ascii
 [IO.Directory]::Move($stage,$dest)
 Write-Host ($msg.ready -f $dest)
 if($publish){
  $upload=@($assets | ForEach-Object {Join-Path $dest $_})
  $upload+="$dest\SHA256SUMS.txt"
  gh release create "v$version" @upload --repo $repo --target $sha --title ($msg.title -f $version) --notes ($msg.notes -f $sha) --prerelease --latest=false
  if($LASTEXITCODE){throw $msg.error5}
 }
 if(!$BuildOnly -and $c.open_output){Start-Process explorer.exe -ArgumentList ('"'+$dest+'"')}
} finally {
 Set-Location -LiteralPath $PSScriptRoot
 if((Split-Path $work -Leaf) -match '^work-[a-f0-9]{32}$'){Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue}
}
