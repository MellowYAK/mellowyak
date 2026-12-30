# User-facing text must use translation keys only, including English. Edit language resources first.
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$m=Get-Content -Encoding UTF8 -Raw build.en.json | ConvertFrom-Json
$keys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($line in Get-Content -Encoding UTF8 languages.txt){
 if($line.StartsWith('#')){continue}
 $a=$line.Split('|')
 if($a.Count -ne 3 -or $a[0] -cnotmatch '^[A-Za-z][A-Za-z0-9_.]+$' -or !$a[1].Trim() -or !$a[2].Trim() -or !$keys.Add($a[0])){throw ($m.invalid+' '+$a[0])}
 $slots='\{[0-9]+\}'
 if((([regex]::Matches($a[1],$slots)|ForEach-Object Value|Sort-Object) -join ',') -ne (([regex]::Matches($a[2],$slots)|ForEach-Object Value|Sort-Object) -join ',')){throw ($m.format+' '+$a[0])}
}
$english=@{};foreach($line in Get-Content -Encoding UTF8 languages.txt){if(!$line.StartsWith('#')){$a=$line.Split('|');$english[$a[0]]=$a}}
foreach($file in 'languages.he.txt','languages.ar.txt'){
 $own=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
 foreach($line in Get-Content -Encoding UTF8 $file){
  if($line.StartsWith('#')){continue}
  $a=$line.Split('|')
  if($a.Count -ne 2 -or !$a[1].Trim() -or !$keys.Contains($a[0]) -or !$own.Add($a[0])){throw ($m.invalid+' '+$file+' '+$a[0])}
  if((([regex]::Matches($english[$a[0]][1],'\{[0-9]+\}')|ForEach-Object Value|Sort-Object) -join ',') -ne (([regex]::Matches($a[1],'\{[0-9]+\}')|ForEach-Object Value|Sort-Object) -join ',')){throw ($m.format+' '+$file+' '+$a[0])}
 }
 # A text that is the same in English and Russian is a name or a sign and stays as it is.
 foreach($key in $keys){if(!$own.Contains($key) -and !$key.StartsWith('he.') -and $english[$key][1] -cne $english[$key][2]){throw ($m.missing+' '+$file+' '+$key)}}
}
$words=Get-Content -Encoding UTF8 -Raw words.json | ConvertFrom-Json
# Letters outside the Latin alphabet belong in languages.txt or words.json. Ranges such as those that recognise a script are no words.
$letters='[\u0400-\u04FF\u0590-\u05FF]'
foreach($f in Get-ChildItem -Path *.cs,*.py,*.cmd,*.ps1,tools/YakCompiler/*.cmd,tools/YakCompiler/*.ps1){
 $source=Get-Content -LiteralPath $f.FullName -Raw -Encoding UTF8
 if($source.Split([char]10)[0] -notmatch 'translation keys only'){throw ($m.header+' '+$f.Name)}
 foreach($match in [regex]::Matches($source,'\b(?:L|Option|tr)\("([^"]+)"\)')){
  if(!$keys.Contains($match.Groups[1].Value)){throw ($m.missing+' '+$match.Value)}
 }
 foreach($match in [regex]::Matches($source,'\bspoken\("([^"]+)"\)|\bSpoken\["([^"]+)"\]')){
  $key=$match.Groups[1].Value+$match.Groups[2].Value
  if(!$words.PSObject.Properties[$key]){throw ($m.missing+' '+$match.Value)}
 }
 # A second function with the same name silently takes the place of the first one.
 if($f.Extension -eq '.py'){$twice=[regex]::Matches($source,'(?m)^(?:def|class) (\w+)')|ForEach-Object{$_.Groups[1].Value}|Group-Object -CaseSensitive|Where-Object Count -gt 1|Select-Object -First 1;if($twice){throw ($m.twice+' '+$f.Name+' '+$twice.Name)}}
 if($f.Extension -in '.cs','.py'){
  $number=0
  foreach($line in $source.Split([char]10)){
   $number++
   if(($line -creplace ($letters+'-'+$letters),'') -cmatch ($letters+'{3}')){throw ($m.word+' '+$f.Name+':'+$number)}
  }
 }
 # A unit is a word too: 5 GB is written differently in another language. It stands in languages.txt with its number.
 if($f.Extension -eq '.cs' -and $source -cmatch '"[^"\r\n]{0,12} (?:GB|MB|KB|ms|sec|min|tokens?)(?: ·[^"\r\n]*)?"'){throw ($m.literal+' '+$f.Name+' '+$Matches[0])}
 if($f.Extension -eq '.cs' -and $source -cmatch '"(?!Segoe |Windows work"|404 )[A-Z][a-z]+(?:,? [a-z]+)+[^"]*"'){throw ($m.literal+' '+$f.Name+' '+$Matches[0])}
 if($f.Extension -eq '.cs' -and $source -cmatch '(?:\b(?:Content|Title|ToolTip|Text)\s*=\s*"(?!qwen2\.5:7b"|[0-9]+")[^"]+"|\bAdd\(\w+,\s*"|\bMenuItem\("|AskBox\.Show\(")'){throw ($m.literal+' '+$f.Name+' '+$Matches[0])}
}
