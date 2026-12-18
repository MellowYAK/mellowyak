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
foreach($f in Get-ChildItem -Path *.cs,*.py,*.cmd,*.ps1,tools/YakCompiler/*.cmd,tools/YakCompiler/*.ps1){
 $source=Get-Content -LiteralPath $f.FullName -Raw -Encoding UTF8
 if($source.Split([char]10)[0] -notmatch 'translation keys only'){throw ($m.header+' '+$f.Name)}
 foreach($match in [regex]::Matches($source,'\b(?:L|Option|tr)\("([^"]+)"\)')){
  if(!$keys.Contains($match.Groups[1].Value)){throw ($m.missing+' '+$match.Value)}
 }
 if($f.Extension -eq '.cs' -and $source -cmatch '(?:\b(?:Content|Title|ToolTip|Text)\s*=\s*"(?!qwen2\.5:7b"|[0-9]+")[^"]+"|\bAdd\(\w+,\s*"|\bMenuItem\("|MessageBox\.Show\(")'){throw ($m.literal+' '+$f.Name+' '+$Matches[0])}
}
