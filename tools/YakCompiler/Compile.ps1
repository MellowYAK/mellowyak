# User-facing text must use translation keys only, including English. Edit language resources first.
param([switch]$BuildOnly)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$msg=Get-Content -Raw -Encoding UTF8 .\en.json | ConvertFrom-Json
$c=Get-Content -Raw .\YakCompiler.settings.json|ConvertFrom-Json
if($c.repository -ne 'MellowYAK/mellowyak' -or $c.branch -notmatch '^[\w./-]+$' -or $c.branch.StartsWith('-')){throw $msg.error0}
$publish=$false
if(!$BuildOnly){
 Write-Host ($msg.header -f $c.repository,$c.branch)
 $choice=Read-Host $msg.menu
 if($choice -eq 'q'){return}
 if($choice -eq '2'){$publish=$true}
}
$repo=$c.repository
$work=Join-Path $PSScriptRoot ('work-'+[guid]::NewGuid().ToString('N'))
git clone --quiet --depth 1 --single-branch --branch $c.branch "https://github.com/$repo.git" $work
if($LASTEXITCODE){throw $msg.error1}
$sha=git -C $work rev-parse HEAD
if($LASTEXITCODE){throw $msg.error2}
$version=(Get-Content -LiteralPath "$work\VERSION" -Raw).Trim()
if($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.]+)?$'){throw $msg.error3}
Write-Host ($msg.build -f $version,$sha)
$dest=Join-Path $PSScriptRoot ("Builds\HeyYak-$version-"+(Get-Date -Format yyyyMMdd-HHmmss))
New-Item -Type Directory -Path $dest|Out-Null
& "$work\build.cmd"
if($LASTEXITCODE){throw $msg.error4}
$files=@('HeyYak.exe','worker.py','requirements.txt')
if(Test-Path "$work\runtime_yak.py"){$files+='runtime_yak.py'}
foreach($name in $files){
 $base=if($name -eq 'requirements.txt'){$work}else{"$work\dist"}
 $item=Get-Item -LiteralPath "$base\$name"
 if(!$item.Length -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw ($msg.invalid -f $name)}
 Copy-Item -LiteralPath $item.FullName -Destination $dest
}
"$version $sha"|Set-Content "$dest\VERSION.txt" -Encoding Ascii
$files+='VERSION.txt'
$inputs=@($files|ForEach-Object {Join-Path $dest $_})
$zip="$dest\HeyYak-$version-win-x64.zip"
Compress-Archive -LiteralPath $inputs -DestinationPath $zip
$sum="$dest\SHA256SUMS.txt"
@($inputs+$zip)|ForEach-Object { (Get-FileHash -LiteralPath $_).Hash+'  '+(Split-Path $_ -Leaf) }|Set-Content $sum -Encoding Ascii
Set-Location $PSScriptRoot
if((Split-Path $work -Leaf) -match '^work-[a-f0-9]{32}$'){Remove-Item -LiteralPath $work -Recurse -Force}
Write-Host ($msg.ready -f $dest)
if($publish){
 gh release create "v$version" $zip $sum --repo $repo --target $sha --title ($msg.title -f $version) --notes ($msg.notes -f $sha) --prerelease --latest=false
 if($LASTEXITCODE){throw $msg.error5}
}
if(!$BuildOnly -and $c.open_output){Start-Process explorer.exe -ArgumentList ('"'+$dest+'"')}
