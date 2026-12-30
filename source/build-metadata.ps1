param(
    [Parameter(Mandatory=$true)][string]$Python,
    [Parameter(Mandatory=$true)][string]$Destination,
    [Parameter(Mandatory=$true)][string]$BuildRoot
)
$ErrorActionPreference='Stop'
$destination=[IO.Path]::GetFullPath($Destination)
$build=[IO.Path]::GetFullPath($BuildRoot)
if((Test-Path -LiteralPath (Join-Path $destination 'metadata-tag')) -or (Test-Path -LiteralPath $build)) {
    throw 'Choose a new metadata output and build directory.'
}
New-Item -ItemType Directory -Path $build | Out-Null
$env:PYINSTALLER_CONFIG_DIR=Join-Path $build 'cache'
$env:PYTHONDONTWRITEBYTECODE='1'
& $Python -B -m PyInstaller --clean --onedir --console --name metadata-tag --collect-submodules mutagen --distpath $destination --workpath (Join-Path $build 'work') --specpath $build (Join-Path $PSScriptRoot 'metadata/metadata_cli.py')
if($LASTEXITCODE -ne 0) { throw 'Metadata build failed.' }
Get-FileHash -LiteralPath (Join-Path $destination 'metadata-tag/metadata-tag.exe')
