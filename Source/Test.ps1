param([string]$Archive)
$ErrorActionPreference='Stop'
$results=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\TestResults'))
New-Item -ItemType Directory -Force $results | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common=@('/nologo','/target:exe','/platform:x64','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll',('/win32manifest:'+(Join-Path $PSScriptRoot 'app.manifest')),(Join-Path $PSScriptRoot 'SmoppcNext.cs'),(Join-Path $PSScriptRoot 'Updates.cs'),(Join-Path $PSScriptRoot 'UpdateInstaller.cs'))
$test=Join-Path $results 'InterfaceTests.exe'
& $compiler ('/out:'+$test) /main:InterfaceTests @common (Join-Path $PSScriptRoot 'InterfaceTests.cs')
if($LASTEXITCODE -ne 0){throw 'Test compilation failed'}
Copy-Item (Join-Path $PSScriptRoot 'app.config') ($test+'.config') -Force
& $test
if($LASTEXITCODE -ne 0){throw 'Interface/update tests failed'}
if($Archive){
 $test=Join-Path $results 'ExtractionTests.exe'
 & $compiler ('/out:'+$test) /main:Tests @common (Join-Path $PSScriptRoot 'Tests.cs')
 if($LASTEXITCODE -ne 0){throw 'Extraction test compilation failed'}
 Copy-Item (Join-Path $PSScriptRoot 'app.config') ($test+'.config') -Force
 & $test (Join-Path $results ([Guid]::NewGuid().ToString('N'))) $Archive
 if($LASTEXITCODE -ne 0){throw 'Extraction tests failed'}
}

