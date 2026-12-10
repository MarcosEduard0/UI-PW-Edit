param()
$ErrorActionPreference = 'Stop'
$workspace = Split-Path $PSScriptRoot -Parent
$dependencyDir = Join-Path $workspace 'UIEdit\obj\dependencies'
$archivePath = Join-Path $dependencyDir 'FreeImage3180Win32Win64.zip'
$libraryDir = Join-Path $workspace 'Library\x64'
$sourceDir = Join-Path $dependencyDir 'FreeImageNet-source'
$sourcePrefix = 'FreeImage/Wrapper/FreeImage.NET/cs/Library/'
$downloadUrl = 'https://downloads.sourceforge.net/project/freeimage/Binary%20Distribution/3.18.0/FreeImage3180Win32Win64.zip'
$expectedHash = 'D546D5F3314DA5DBF6A6E5686585DA9B2A7FAD3DC6DA8F96F252348742247D8E'

New-Item -ItemType Directory -Path $dependencyDir, $libraryDir, $sourceDir -Force | Out-Null
if (-not (Test-Path -LiteralPath $archivePath)) {
    & curl.exe --location --fail --max-time 120 --output $archivePath $downloadUrl
    if ($LASTEXITCODE -ne 0) { throw 'Nao foi possivel baixar o pacote oficial da FreeImage.' }
}
if ((Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash -ne $expectedHash) {
    throw 'O SHA-256 do pacote FreeImage nao corresponde ao pacote oficial validado neste projeto.'
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
$sourceFiles = @()
try {
    foreach ($entry in $archive.Entries) {
        $targetPath = $null
        if ($entry.FullName -eq 'FreeImage/Dist/x64/FreeImage.dll') {
            $targetPath = Join-Path $libraryDir 'FreeImage.dll'
        } elseif ($entry.FullName -match '^FreeImage/(license-(fi|gplv2|gplv3)\.txt)$') {
            $targetPath = Join-Path $libraryDir $Matches[1]
        } elseif ($entry.FullName.StartsWith($sourcePrefix) -and $entry.FullName.EndsWith('.cs')) {
            $relativePath = $entry.FullName.Substring($sourcePrefix.Length).Replace('/', '\')
            $targetPath = [IO.Path]::GetFullPath((Join-Path $sourceDir $relativePath))
            if (-not $targetPath.StartsWith(([IO.Path]::GetFullPath($sourceDir) + '\'), [StringComparison]::OrdinalIgnoreCase)) {
                throw 'O arquivo fonte do pacote aponta para fora do diretorio de dependencias.'
            }
            $sourceFiles += $targetPath
        }
        if ($targetPath) {
            New-Item -ItemType Directory -Path (Split-Path $targetPath -Parent) -Force | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $targetPath, $true)
        }
    }
} finally { $archive.Dispose() }
if ($sourceFiles.Count -eq 0) { throw 'O pacote nao contem os fontes do wrapper FreeImage.NET.' }

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$arguments = @('/nologo', '/target:library', '/platform:x64', '/unsafe', '/optimize+',
    ('/out:' + (Join-Path $libraryDir 'FreeImageNET.dll')), '/reference:System.Drawing.dll') + $sourceFiles
& $compiler $arguments
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar FreeImageNET para x64.' }
Write-Output "FreeImage x64 preparada em $libraryDir"
