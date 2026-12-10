param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug')
$ErrorActionPreference = 'Stop'
$workspace = Split-Path $PSScriptRoot -Parent
$buildDir = Join-Path $workspace "UIEdit\bin\$Configuration"
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (-not $msbuild) { throw 'MSBuild do Visual Studio nao foi encontrado.' }
& $msbuild (Join-Path $workspace 'UIEdit.sln') /t:Build "/p:Configuration=$Configuration" /nologo /verbosity:minimal
if ($LASTEXITCODE -ne 0) { throw 'A compilacao do UIEdit falhou.' }
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\WPF'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$references = @('PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll') | ForEach-Object { '/reference:' + (Join-Path $wpf $_) }
& $compiler /nologo /target:exe /platform:x86 "/out:$buildDir\UIEdit.SmokeTests.exe" "/reference:$buildDir\UIEdit.exe" "/reference:$buildDir\ICSharpCode.AvalonEdit.dll" /reference:System.Xaml.dll /reference:System.Xml.Linq.dll $references (Join-Path $PSScriptRoot 'UIEdit.SmokeTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'A compilacao dos testes falhou.' }
& (Join-Path $buildDir 'UIEdit.SmokeTests.exe')
if ($LASTEXITCODE -ne 0) { throw 'Os testes falharam.' }
