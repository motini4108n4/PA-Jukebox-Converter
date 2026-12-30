param([Parameter(Mandatory=$true)][string]$PackageRoot)
$ErrorActionPreference='Stop'
$package=[IO.Path]::GetFullPath($PackageRoot)
$runtime=Join-Path $package 'rom-trial'
if(-not (Test-Path (Join-Path $runtime 'python-runtime/python.exe'))){throw 'Prepare the pinned CPython embeddable runtime before building metadata.'}
$source=Join-Path $PSScriptRoot '..'
$arc=Join-Path $source 'corresponding-source/Mutagen-1.48.1-Source-no-test-media.zip'
$lock=Get-Content (Join-Path $source 'shared-source-lock.json') -Raw|ConvertFrom-Json
if((Get-FileHash -LiteralPath $arc).Hash -ne $lock.'Mutagen-1.48.1-Source-no-test-media.zip'.sha256){throw 'Mutagen archive hash mismatch'}
$tool=Join-Path $package 'tools/metadata-tag'
if(Test-Path $tool){throw 'Choose a clean package without an existing metadata writer.'}
New-Item -ItemType Directory -Path $tool|Out-Null
& python -B (Join-Path $PSScriptRoot 'metadata/install_mutagen.py') $arc $runtime
if($LASTEXITCODE){throw 'Mutagen source installation failed.'}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'metadata/metadata_cli.py'),(Join-Path $PSScriptRoot 'metadata/tag_backend.py') -Destination $runtime
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /codepage:65001 /platform:x64 /target:exe /reference:System.Drawing.dll /reference:System.Web.Extensions.dll "/out:$tool/metadata-tag.exe" (Join-Path $PSScriptRoot 'metadata/MetadataTag.cs')
if($LASTEXITCODE){throw 'Metadata wrapper build failed.'}
Get-FileHash (Join-Path $tool 'metadata-tag.exe')
