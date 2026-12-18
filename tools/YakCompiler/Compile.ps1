param([switch]$BuildOnly)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$c=Get-Content -Raw .\YakCompiler.settings.json|ConvertFrom-Json
if($c.repository -ne 'MellowYAK/mellowyak' -or $c.branch -notmatch '^[\w./-]+$' -or $c.branch.StartsWith('-')){throw 'Invalid source'}
$publish=$false
if(!$BuildOnly){
 Write-Host "Hey Yak | $($c.repository) | $($c.branch)"
 $choice=Read-Host '1 Build only [default]   2 Build and publish GitHub prerelease   Q Quit'
 if($choice -eq 'q'){return}
 if($choice -eq '2'){$publish=$true}
}
$repo=$c.repository
$work=Join-Path $PSScriptRoot ('work-'+[guid]::NewGuid().ToString('N'))
git clone --quiet --depth 1 --single-branch --branch $c.branch "https://github.com/$repo.git" $work
if($LASTEXITCODE){throw 'Git clone failed'}
$sha=git -C $work rev-parse HEAD
if($LASTEXITCODE){throw 'Git revision missing'}
$version=(Get-Content -LiteralPath "$work\VERSION" -Raw).Trim()
if($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.]+)?$'){throw 'Invalid VERSION'}
Write-Host "Hey Yak $version $sha"
$dest=Join-Path $PSScriptRoot ("Builds\HeyYak-$version-"+(Get-Date -Format yyyyMMdd-HHmmss))
New-Item -Type Directory -Path $dest|Out-Null
& "$work\build.cmd"
if($LASTEXITCODE){throw 'Compilation failed'}
$files=@('HeyYak.exe','worker.py','requirements.txt')
if(Test-Path "$work\runtime_yak.py"){$files+='runtime_yak.py'}
foreach($name in $files){
 $base=if($name -eq 'requirements.txt'){$work}else{"$work\dist"}
 $item=Get-Item -LiteralPath "$base\$name"
 if(!$item.Length -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Invalid output $name"}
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
Write-Host "Ready $dest"
if($publish){
 gh release create "v$version" $zip $sum --repo $repo --target $sha --title "Hey Yak $version" --notes "Windows x64. Source $sha. Requires local dependencies." --prerelease --latest=false
 if($LASTEXITCODE){throw 'Release failed. Check gh login or existing tag. Local build retained.'}
}
if(!$BuildOnly -and $c.open_output){Start-Process explorer.exe -ArgumentList ('"'+$dest+'"')}
