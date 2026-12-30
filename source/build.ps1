param([string]$OutputDirectory = (Join-Path $PSScriptRoot '..\build-unified'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows .NET Framework 4.x C# compiler was not found.' }
$destination = [IO.Path]::GetFullPath($OutputDirectory)
$gui = Join-Path $destination 'AdventureUnified.exe'
$cli = Join-Path $destination 'AdventureExport.exe'
$native = Join-Path $destination 'AdventureNativeReview.exe'
if ((Test-Path -LiteralPath $gui) -or (Test-Path -LiteralPath $cli) -or (Test-Path -LiteralPath $native)) { throw 'Output executables already exist. Choose a new output directory.' }
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$backend = @('Pipeline.cs','MetadataServer.cs','PcmReader.cs','Recording.cs','ContainerReader.cs','Preview.cs','SequenceEvidence.cs','SequenceLoopMap.cs','BankSamples.cs','GuiWorker.cs','EditionGuard.cs','RuntimeLoopReview.cs','DmaReview.cs','DmaContinuity.cs','DmaPhaseEvidence.cs') | ForEach-Object { Join-Path $PSScriptRoot "backend\$_" }
$containers = @('Formats.cs','Containers.cs','Audio.cs','Swd.cs','Pipeline.cs','Texts.cs') | ForEach-Object { Join-Path $PSScriptRoot "containers\$_" }
$references = @('/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Web.Extensions.dll')
$common = @('/nologo','/codepage:65001','/optimize+','/platform:x64') + $references
$boundary = Join-Path $PSScriptRoot 'NativeBoundaryReview.cs'
$audit = Join-Path $PSScriptRoot 'NativeSequenceAudit.cs'
$bus = Join-Path $PSScriptRoot 'BusAccountingReview.cs'
$track = Join-Path $PSScriptRoot 'TrackLoopReview.cs'
$markers = Join-Path $PSScriptRoot 'MarkerReview.cs'
$joins = Join-Path $PSScriptRoot 'BoundaryContinuityReview.cs'
$anchors = Join-Path $PSScriptRoot 'VoiceAnchorReview.cs'
$controls = Join-Path $PSScriptRoot 'ControlAndTerminalReview.cs'
$batchReview = Join-Path $PSScriptRoot 'BatchEvidenceReview.cs'
 $loopReview = Join-Path $PSScriptRoot 'LoopTargetReview.cs'
 $sampleReview = Join-Path $PSScriptRoot 'SampleAnchorReview.cs'
 $clockReview = Join-Path $PSScriptRoot 'LogicalClockReview.cs'
 $continuityProbe = Join-Path $PSScriptRoot 'ContinuityProbe.cs'
 $renderReview = Join-Path $PSScriptRoot 'RenderEvidenceReview.cs'
 $voiceReview = Join-Path $PSScriptRoot 'VoiceRenderProbe.cs'
 & $compiler @common '/target:winexe' '/main:AdventureUnified.Entry' "/out:$gui" (Join-Path $PSScriptRoot 'Entry.cs') (Join-Path $PSScriptRoot 'Language.cs') (Join-Path $PSScriptRoot 'ScenePicker.cs') (Join-Path $PSScriptRoot 'FloorInspector.cs') (Join-Path $PSScriptRoot 'UnifiedForm.cs') (Join-Path $PSScriptRoot 'NativeCapture.cs') (Join-Path $PSScriptRoot 'DmaSession.cs') (Join-Path $PSScriptRoot 'DmaForm.cs') $boundary $audit $bus $track $markers $joins $anchors $controls $batchReview $renderReview $voiceReview $loopReview $sampleReview $clockReview $continuityProbe @backend @containers
if ($LASTEXITCODE -ne 0) { throw 'GUI compilation failed.' }
& $compiler @common '/target:exe' '/main:AdventureExport.Program' "/out:$cli" (Join-Path $PSScriptRoot 'backend\Program.cs') $boundary @backend @containers
if ($LASTEXITCODE -ne 0) { throw 'CLI compilation failed.' }
 & $compiler @common '/target:exe' '/main:AdventureNativeReview.NativeReviewCli' "/out:$native" (Join-Path $PSScriptRoot 'NativeCapture.cs') (Join-Path $PSScriptRoot 'DmaSession.cs') (Join-Path $PSScriptRoot 'Language.cs') $boundary @backend @containers $audit $bus $track $markers $joins $anchors $controls $batchReview $renderReview $voiceReview $loopReview $sampleReview $clockReview $continuityProbe
if ($LASTEXITCODE -ne 0) { throw 'Native review CLI compilation failed.' }
Get-FileHash -Algorithm SHA256 -LiteralPath $gui,$cli,$native | Format-Table -AutoSize
