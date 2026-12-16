param([string]$Executable="out/SpoolManager.exe")
$ErrorActionPreference='Stop'
[xml]$layout=Get-Content Main.xaml -Raw
$names=$layout.SelectNodes('//*[@Name]') | ForEach-Object {$_.GetAttribute('Name')}
$refs=[regex]::Matches((Get-Content Main.cs -Raw),'Find<\w+>\("(\w+)"\)')
foreach($ref in $refs){if($ref.Groups[1].Value -cnotin $names){throw 'Missing control'}}
$bytes=[IO.File]::ReadAllBytes((Resolve-Path $Executable))
$offset=[BitConverter]::ToInt32($bytes,60)
if([BitConverter]::ToUInt16($bytes,$offset+4) -ne 0x8664 -or [BitConverter]::ToUInt16($bytes,$offset+92) -ne 2){throw 'Expected Windows x64 GUI'}
"PASS - XML, $($refs.Count) named control references, x64 GUI header"



