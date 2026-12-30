param([string]$OutputDirectory=(Join-Path $PSScriptRoot '..\Current Build'))
$ErrorActionPreference='Stop'
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach($kind in @('winexe','exe')){
 $name=if($kind -eq 'winexe'){'Space Marine 1 - SMOPPC Reforged.exe'}else{'Space Marine 1 - SMOPPC Reforged CLI.exe'}
 & $compiler /nologo ('/target:'+$kind) /platform:x64 /optimize+ ('/win32manifest:'+(Join-Path $PSScriptRoot 'app.manifest')) /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll ('/out:'+(Join-Path $OutputDirectory $name)) (Join-Path $PSScriptRoot 'SmoppcNext.cs') (Join-Path $PSScriptRoot 'Updates.cs') (Join-Path $PSScriptRoot 'AssemblyInfo.cs') (Join-Path $PSScriptRoot 'UpdateInstaller.cs')
 if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'app.config') -Destination (Join-Path $OutputDirectory ($name+'.config')) -Force
}
foreach($name in @('README.md','CREDITS.md','LICENSE')){Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('..\'+$name)) -Destination $OutputDirectory -Force}
