param([Parameter(Mandatory=$true)][string]$WorkDirectory,[ValidateSet('terminal','loop','extended')][string]$Variant='terminal')
$ErrorActionPreference='Stop'
$work=[IO.Path]::GetFullPath($WorkDirectory)
if(Test-Path -LiteralPath $work){throw 'Choose a new anonymous directory.'}
# Use an anonymous build location; do not include personal profile names in the path.
& python -B (Join-Path $PSScriptRoot 'prepare_direct_native.py') --work $work --variant $Variant
if($LASTEXITCODE -ne 0){throw 'Source preparation failed.'}
$cm='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$ms='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe'
$flags=@('-DENABLE_NOGUI=ON','-DENABLE_HEADLESS=ON','-DENABLE_QT=OFF','-DENABLE_ANALYTICS=OFF','-DENABLE_AUTOUPDATE=OFF','-DENABLE_VULKAN=OFF','-DENABLE_CUBEB=OFF','-DENABLE_SDL=OFF','-DENABLE_LLVM=OFF','-DENABLE_TESTS=OFF','-DENABLE_LTO=OFF','-DUSE_MGBA=OFF','-DUSE_UPNP=OFF','-DUSE_RETRO_ACHIEVEMENTS=OFF','-DFETCHCONTENT_FULLY_DISCONNECTED=ON','-DCMAKE_SUPPRESS_REGENERATION=ON')
& $cm -S (Join-Path $work 'native-src') -B (Join-Path $work 'native-build') -G 'Visual Studio 17 2022' -A x64 @flags
if($LASTEXITCODE -ne 0){throw 'Configuration failed.'}
& $ms (Join-Path $work 'native-build\Source\Core\DolphinNoGUI\dolphin-nogui.vcxproj') /t:Build /p:Configuration=Release /p:Platform=x64 /p:BuildProjectReferences=true /p:UseSharedCompilation=false /m:1 /nr:false
if($LASTEXITCODE -ne 0){throw 'Build failed.'}
Get-FileHash (Join-Path $work 'native-build\Binaries\DolphinNoGUI.exe')
