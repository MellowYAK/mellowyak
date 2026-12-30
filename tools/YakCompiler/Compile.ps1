# User-facing text must use translation keys only, including English. Edit language resources first.
param([switch]$BuildOnly,[switch]$PrepareOnly,[ValidateSet('zip','exe','both','folder')][string]$Format,[string]$CommitMessage)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$msg=Get-Content -Raw -Encoding UTF8 .\en.json | ConvertFrom-Json
$c=Get-Content -Raw -Encoding UTF8 .\YakCompiler.settings.json | ConvertFrom-Json
if($c.repository -ne 'MellowYAK/mellowyak' -or $c.branch -ne 'main'){throw $msg.error0}
$repo=$c.repository
$publish=$false
if(!$Format){$Format=if($c.output_format){$c.output_format}else{'zip'}}
if(!$BuildOnly -and !$PrepareOnly){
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
$localSource=Join-Path $PSScriptRoot 'src'
if(!(Test-Path -LiteralPath "$localSource\.git")){$localSource=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))}
$useLocal=Test-Path -LiteralPath "$localSource\.git"
$stage="$work\out"
$app="$stage\HeyYak"
$py="$app\Python"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -ItemType Directory -Path $work | Out-Null
try {
 $ProgressPreference='SilentlyContinue'
 [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
 if($useLocal){
  $src=$localSource
  $branch=(git -C $src branch --show-current).Trim()
  $remote=(git -C $src remote get-url origin).Trim()
  if($LASTEXITCODE -or $branch -ne 'main' -or $remote -notmatch '^https://github\.com/MellowYAK/mellowyak(\.git)?$'){throw $msg.gitSource}
  git -C $src fetch origin main
  if($LASTEXITCODE){throw $msg.gitFetch}
  $head=(git -C $src rev-parse HEAD).Trim()
  $upstream=(git -C $src rev-parse origin/main).Trim()
  if($LASTEXITCODE -or $head -ne $upstream){throw $msg.gitDiverged}
  $sha=$head
 }elseif(Get-Command git.exe -ErrorAction SilentlyContinue){
 git clone --quiet --depth 1 --single-branch --branch main "https://github.com/$repo.git" $src
 if($LASTEXITCODE){throw $msg.error1}
 $sha=git -C $src rev-parse HEAD
 if($LASTEXITCODE -or $sha -notmatch '^[a-f0-9]{40}$'){throw $msg.error2}
 }else{
  $sha=(Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/commits/main" -Headers @{'User-Agent'='HeyYakCompiler'}).sha
  if($sha -notmatch '^[a-f0-9]{40}$'){throw $msg.error2}
  Invoke-WebRequest -UseBasicParsing -Uri "https://codeload.github.com/$repo/zip/$sha" -OutFile "$work\source.zip"
  [IO.Compression.ZipFile]::ExtractToDirectory("$work\source.zip","$work\source")
  $src=(Get-ChildItem -LiteralPath "$work\source" -Directory | Select-Object -First 1).FullName
  if(!$src){throw $msg.error1}
 }
 $version=(Get-Content -LiteralPath "$src\VERSION" -Raw).Trim()
 if($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.]+)?$'){throw $msg.error3}
 Write-Host $msg.python
 $sdk=Join-Path $PSScriptRoot 'SDK\Portable'
 New-Item -ItemType Directory -Path $sdk -Force | Out-Null
 $key=(Get-FileHash -LiteralPath "$src\requirements.txt").Hash.Substring(0,20)
 $bundle="$sdk\cp31210-x64-$key.zip"
 $stamp="$bundle.sha256"
 if(!(Test-Path -LiteralPath $stamp) -or !(Test-Path -LiteralPath $bundle) -or (Get-FileHash -LiteralPath $bundle).Hash -ne (Get-Content -Raw -LiteralPath $stamp).Trim()){
 $runtime="$work\python.zip"
 Invoke-WebRequest -UseBasicParsing -Uri 'https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip' -OutFile $runtime
 $signatureFile="$work\runtime.json"
 Invoke-WebRequest -UseBasicParsing -OutFile $signatureFile -Uri 'https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip.sigstore'
 $signature=Get-Content -LiteralPath $signatureFile -Raw -Encoding UTF8 | ConvertFrom-Json
 $digest=$signature.messageSignature.messageDigest
 $expected=[BitConverter]::ToString([Convert]::FromBase64String($digest.digest)).Replace('-','')
 if($digest.algorithm -ne 'SHA2_256' -or $expected -ne (Get-FileHash -LiteralPath $runtime -Algorithm SHA256).Hash){throw $msg.checksum}
 $basePy="$work\py"
 [IO.Compression.ZipFile]::ExtractToDirectory($runtime,$basePy)
 if(!(Test-Path -LiteralPath "$basePy\python312._pth")){throw $msg.runtime}
 @('python312.zip','.','Lib\site-packages','import site') | Set-Content "$basePy\python312._pth" -Encoding Ascii
 $pip="$sdk\pip-25.1.1-py3-none-any.whl"
 if(!(Test-Path -LiteralPath "$pip.sha256") -or !(Test-Path -LiteralPath $pip) -or (Get-FileHash -LiteralPath $pip).Hash -ne (Get-Content -Raw -LiteralPath "$pip.sha256").Trim()){
  $meta=Invoke-RestMethod -Uri 'https://pypi.org/pypi/pip/25.1.1/json'
  $wheel=$meta.urls | Where-Object {$_.filename -eq 'pip-25.1.1-py3-none-any.whl'}
  if($wheel.url -notlike 'https://files.pythonhosted.org/*'){throw $msg.pip}
  Invoke-WebRequest -UseBasicParsing -Uri $wheel.url -OutFile "$work\pip.whl"
  if((Get-FileHash -LiteralPath "$work\pip.whl").Hash -ne $wheel.digests.sha256){throw $msg.checksum}
  Copy-Item -LiteralPath "$work\pip.whl" -Destination $pip -Force
  $wheel.digests.sha256 | Set-Content -LiteralPath "$pip.sha256" -Encoding Ascii
 }
 $wheels="$sdk\wheels"
 New-Item -ItemType Directory -Force -Path $wheels | Out-Null
 [IO.Compression.ZipFile]::ExtractToDirectory($pip,"$work\pip")
 $run=@('-I','-B','-c',"import sys,runpy;sys.path.insert(0,sys.argv.pop(1));runpy.run_module('pip',run_name='__main__')","$work\pip",'--isolated','--disable-pip-version-check','--no-cache-dir')
 & "$basePy\python.exe" @run download --only-binary=:all: --dest $wheels -r "$src\requirements.txt"
 if($LASTEXITCODE){throw $msg.pip}
 & "$basePy\python.exe" @run install --no-warn-script-location --no-compile --only-binary=:all: --no-index --find-links $wheels --target "$basePy\Lib\site-packages" -r "$src\requirements.txt"
 if($LASTEXITCODE){throw $msg.pip}
 [IO.Compression.ZipFile]::CreateFromDirectory($basePy,"$work\ready.zip")
 & "$basePy\python.exe" -I -B -c "import psutil,win32api;from PIL import Image;from pywinauto import Desktop;from mcp import ClientSession;from mcp.client.streamable_http import streamablehttp_client"
 if($LASTEXITCODE){throw $msg.runtime}
 Copy-Item -LiteralPath "$work\ready.zip" -Destination $bundle -Force
 (Get-FileHash -LiteralPath $bundle).Hash | Set-Content -LiteralPath $stamp -Encoding Ascii
 }
 Write-Host ($msg.cached -f $bundle)
 if($PrepareOnly){return}
 Write-Host ($msg.build -f $version,$sha)
 # Keep the running application and its files untouched during a release build.
 $buildSource=$src
 if($useLocal){
  $buildSource=Join-Path $work 'inputs'
  $inputs=git -C $src -c core.quotePath=false ls-files
  if($LASTEXITCODE){throw $msg.error4}
  foreach($relative in $inputs){
   if($relative.Contains('/') -and !$relative.StartsWith('characters/') -and !$relative.StartsWith('tools/YakCompiler/')){continue}
   $target=Join-Path $buildSource $relative
   [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
   Copy-Item -LiteralPath (Join-Path $src $relative) -Destination $target
  }
 }
 & "$buildSource\build.cmd"
 if($LASTEXITCODE){throw $msg.error4}
 if(!(Test-Path -LiteralPath "$buildSource\dist\HeyYak.exe" -PathType Leaf) -or !(Get-Item -LiteralPath "$buildSource\dist\HeyYak.exe").Length){throw $msg.error4}
 if($useLocal){
  git -C $src add -u
  if($LASTEXITCODE){throw $msg.gitStage}
  git -C $src diff --cached --quiet
  if($LASTEXITCODE -eq 1){
   if(!$CommitMessage){$CommitMessage="Build Hey Yak $version"}
   git -C $src commit -m $CommitMessage
   if($LASTEXITCODE){throw $msg.gitCommit}
   git -C $src push origin main
   if($LASTEXITCODE){throw $msg.gitPush}
   Write-Host $msg.gitPushed
  }elseif($LASTEXITCODE -ne 0){throw $msg.gitStage}
  $sha=(git -C $src rev-parse HEAD).Trim()
 }
 $root=Join-Path $PSScriptRoot "Builds\HeyYak-$version"
 $name="HeyYak-$version-win-x64"
 $dest=Join-Path $root ((Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+$sha.Substring(0,8)+'-'+$id.Substring(0,8))
 New-Item -ItemType Directory -Force -Path $py,$root | Out-Null
 foreach($file in @('HeyYak.exe','YakCalibration.exe','worker.py','runtime_yak.py','exam.py','studio.py','models.py','engine.py','expert_plan.py','engines.py','contest.py','backup.py','tuner.py','adapters.py','optimizer.py','bench.py','improve.py','health.py','ceiling.py','sight.py','custom.py','planner.py','probe.py','catalogue.py','hardware.py','history.py','usage_report.py','runs.py','graphics_capture.py','seen.py','THIRD_PARTY_NOTICES.md','LICENSE-APACHE-2.0.txt','setup_speech.py','speech_source_manifest.json','languages.txt','languages.he.txt','languages.ar.txt','words.json','model-list.json','requirements.txt')){
  $base=if($file -eq 'requirements.txt'){$src}else{"$buildSource\dist"}
  $item=Get-Item -LiteralPath "$base\$file"
  if(!$item.Length -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw ($msg.invalid -f $file)}
  Copy-Item -LiteralPath $item.FullName -Destination $app
 }
 # Every script of the build has to be in the package, so that a new file is never left out again.
 foreach($script in (Get-ChildItem -LiteralPath "$buildSource\dist" -Filter *.py -File)){if($script.Name -ne 'speech_runtime.py' -and !(Test-Path -LiteralPath (Join-Path $app $script.Name))){throw ($msg.invalid -f $script.Name)}}
 $exeHash=(Get-FileHash -LiteralPath "$app\HeyYak.exe" -Algorithm SHA256).Hash
 @("$version $sha","HeyYak.exe SHA256 $exeHash") | Set-Content "$app\VERSION.txt" -Encoding Ascii
 [IO.Compression.ZipFile]::ExtractToDirectory($bundle,$py)
 Push-Location $app
 try {
  & "$py\python.exe" -I -B -c "import sys;sys.path.insert(0,'.');import worker,runtime_yak,psutil,win32api,models,history,catalogue,probe;from PIL import Image;from pywinauto import Desktop"
  if($LASTEXITCODE){throw $msg.runtime}
 } finally {Pop-Location}
 $assets=@()
 if($Format -ne 'folder'){
  $zip="$stage\$name.zip"
  [IO.Compression.ZipFile]::CreateFromDirectory($app,$zip)
  $archive=[IO.Compression.ZipFile]::OpenRead($zip)
  try{
   foreach($required in @('HeyYak.exe','YakCalibration.exe','worker.py','runtime_yak.py','exam.py','studio.py','models.py','engine.py','expert_plan.py','engines.py','contest.py','backup.py','tuner.py','adapters.py','optimizer.py','bench.py','improve.py','health.py','ceiling.py','sight.py','custom.py','planner.py','probe.py','catalogue.py','hardware.py','history.py','usage_report.py','runs.py','graphics_capture.py','seen.py','THIRD_PARTY_NOTICES.md','LICENSE-APACHE-2.0.txt','setup_speech.py','speech_source_manifest.json','languages.txt','languages.he.txt','languages.ar.txt','words.json','model-list.json','Python/python.exe','VERSION.txt')){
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
 $hashFiles=if($assets.Count){$assets}else{@('HeyYak\HeyYak.exe','HeyYak\YakCalibration.exe','HeyYak\worker.py','HeyYak\runtime_yak.py','HeyYak\exam.py','HeyYak\studio.py','HeyYak\models.py','HeyYak\engine.py','HeyYak\expert_plan.py','HeyYak\engines.py','HeyYak\contest.py','HeyYak\backup.py','HeyYak\tuner.py','HeyYak\adapters.py','HeyYak\optimizer.py','HeyYak\bench.py','HeyYak\improve.py','HeyYak\health.py','HeyYak\ceiling.py','HeyYak\sight.py','HeyYak\custom.py','HeyYak\planner.py','HeyYak\probe.py','HeyYak\catalogue.py','HeyYak\hardware.py','HeyYak\history.py','HeyYak\usage_report.py','HeyYak\runs.py','HeyYak\graphics_capture.py','HeyYak\seen.py','HeyYak\THIRD_PARTY_NOTICES.md','HeyYak\LICENSE-APACHE-2.0.txt','HeyYak\setup_speech.py','HeyYak\speech_source_manifest.json','HeyYak\languages.txt','HeyYak\languages.he.txt','HeyYak\languages.ar.txt','HeyYak\words.json','HeyYak\model-list.json','HeyYak\Python\python.exe')}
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
