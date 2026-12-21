$ErrorActionPreference='Stop'
& ./build.ps1 -TestBuild
$tests=Start-Process -FilePath (Resolve-Path out/release/SpoolManager.Tests.exe) -ArgumentList '--test' -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -Wait -PassThru
if($tests.ExitCode -ne 0){throw 'Synthetic tests failed'}
"PASS - Offline simulator, backup, restore and WPF tests"
& ./build.ps1 -Portable
& ./check.ps1 -Executable out/release/RFIDSpoolManagerForBambu.exe
$version=(Get-Item out/release/RFIDSpoolManagerForBambu.exe).VersionInfo.ProductVersion
$name="RFIDSpoolManagerForBambu-$version-win-x64"
$zip="out/$name.zip"
$dir=New-Item -ItemType Directory -Path ("out/package-"+[guid]::NewGuid().ToString("N"))
$sourceName="RFIDSpoolManagerForBambu-$version-source.zip"
$sourceZip="out/$sourceName"
$docs=@('LICENSE','QUICKSTART.txt','THIRD_PARTY_NOTICES.md','PRIVACY.md','CODE_SIGNING.md','SECURITY.md','CHANGELOG.md','README.md')
$source=$docs+@('.github/workflows/build.yml','.gitignore','build.ps1','package.ps1','check.ps1','make-icon.ps1','spool.ico','Main.xaml','Main.cs','Catalog.cs','Details.cs','Swatches.cs','Reader.cs','Library.cs','Scan.cs','Write.cs','WriteUI.cs','History.cs','Setup.cs','BackupEnvelope.cs','Transfer.cs','BackupUI.cs','Daily.cs','ReaderErrors.cs','WriteTests.cs')
$archive=[IO.Compression.ZipArchive]::new([IO.File]::Create((Join-Path $PWD $sourceZip)),[IO.Compression.ZipArchiveMode]::Create)
try{
    foreach($item in $source){
        $file=Get-Item -Force -LiteralPath $item
        if($file.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Linked source file $item"}
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$file.FullName,$item) | Out-Null
    }
}finally{$archive.Dispose()}
"$((Get-FileHash $sourceZip).Hash)  $sourceName" | Set-Content "$sourceZip.sha256" -Encoding ascii
$names=@('RFIDSpoolManagerForBambu.exe',$sourceName)+$docs
Copy-Item -LiteralPath out/release/RFIDSpoolManagerForBambu.exe,$sourceZip -Destination $dir.FullName
Copy-Item -LiteralPath $docs -Destination $dir.FullName
$manifest=foreach($entry in $names){
    $hash=(Get-FileHash -LiteralPath (Join-Path $dir.FullName $entry) -Algorithm SHA256).Hash
    "$hash  $entry"
}
$manifest | Set-Content -LiteralPath (Join-Path $dir.FullName SHA256SUMS.txt) -Encoding ascii
$names+='SHA256SUMS.txt'
$files=foreach($entry in $names){Join-Path $dir.FullName $entry}
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
$verify=Join-Path $dir.FullName 'Extracted beta'
Expand-Archive -LiteralPath $zip -DestinationPath $verify
if((Get-ChildItem -LiteralPath $verify -Force -Recurse).Count -ne $names.Count){throw 'Unexpected ZIP contents'}
foreach($entry in $names){
    if((Get-FileHash -LiteralPath (Join-Path $verify $entry)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $dir.FullName $entry)).Hash){throw 'Extraction mismatch'}
}
$hash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
"$hash  $name.zip" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
$manifest
"Verified $zip SHA256 $hash"
$verify
