param([switch]$Portable,[switch]$TestBuild)
$ErrorActionPreference='Stop'
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force out/release | Out-Null
$files=@('Main.cs','Catalog.cs','Details.cs','Swatches.cs','Reader.cs','Library.cs','Scan.cs','Write.cs','WriteUI.cs','History.cs','Setup.cs','BackupEnvelope.cs','Transfer.cs','BackupUI.cs','Daily.cs','ReaderErrors.cs')
$options=@('/nologo','/platform:x64','/target:winexe',"/lib:$fx\WPF",'/r:System.Security.dll,System.Management.dll,PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Web.Extensions.dll','/resource:Main.xaml','/resource:spool.ico','/win32icon:spool.ico','/r:System.IO.Compression.dll')
if($Portable){
    $options+=@('/define:PORTABLE','/optimize+','/out:out\release\RFIDSpoolManagerForBambu.exe')
}else{
    if($TestBuild){$options+='/out:out\release\SpoolManager.Tests.exe'}else{$options+='/out:out\SpoolManager.exe'}
    $files+='WriteTests.cs'
}
& "$fx\csc.exe" @options @files
if ($LASTEXITCODE) { throw 'Compile failed' }



