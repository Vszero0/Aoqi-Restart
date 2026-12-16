param(
    [string]$UnityEditorRoot = $env:UNITY_EDITOR_ROOT
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = (Resolve-Path (Join-Path $scriptDir "..\..\..\..")).Path
if (-not $UnityEditorRoot) {
    $version = (Get-Content -LiteralPath (Join-Path $proj "ProjectSettings\ProjectVersion.txt") -TotalCount 1) -replace '^m_EditorVersion:\s*', ''
    $UnityEditorRoot = @(
        (Join-Path $env:ProgramFiles "Unity\Hub\Editor\$version\Editor\Data")
        (Join-Path ([IO.Path]::GetPathRoot($proj)) "Program Files\$version\Editor\Data")
    ) | Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
    if (-not $UnityEditorRoot) {
        throw "Set UNITY_EDITOR_ROOT or pass -UnityEditorRoot pointing to Unity $version Editor\Data."
    }
}
$out = Join-Path $proj "LocalAssets\work\verify_build"
New-Item -ItemType Directory -Force -Path $out | Out-Null

# Locate Library\ScriptAssemblies & Library\PackageCache, falling back to primary worktree if needed
$libRoot = Join-Path $proj "Library"
if (-not (Test-Path (Join-Path $libRoot "PackageCache"))) {
    $gitCommon = (& git -C $proj rev-parse --git-common-dir 2>$null)
    if ($LASTEXITCODE -eq 0 -and $gitCommon) {
        $commonFull = if ([IO.Path]::IsPathRooted($gitCommon)) { $gitCommon } else { (Resolve-Path (Join-Path $proj $gitCommon)).Path }
        $primaryRoot = Split-Path -Parent $commonFull
        $candidateLib = Join-Path $primaryRoot "Library"
        if (Test-Path (Join-Path $candidateLib "PackageCache")) {
            $libRoot = $candidateLib
            Write-Host "[verify_unity_build] Using primary worktree Library: $libRoot"
        }
    }
}

$dotnet = Join-Path $UnityEditorRoot "NetCoreRuntime\dotnet.exe"
$mono = Join-Path $UnityEditorRoot "MonoBleedingEdge\bin\mono.exe"
$csc = Join-Path $UnityEditorRoot "DotNetSdkRoslyn\csc.dll"
$managed = Join-Path $UnityEditorRoot "Managed"
$engineDir = Join-Path $managed "UnityEngine"
$uiDir = Join-Path $libRoot "ScriptAssemblies"
$mscorlibDir = Join-Path $UnityEditorRoot "MonoBleedingEdge\lib\mono\unityjit-win32"

$newtonsoft = (Get-ChildItem (Join-Path $libRoot "PackageCache") -Recurse -Filter "Newtonsoft.Json.dll" | Where-Object { $_.FullName -notmatch "AOT" } | Select-Object -First 1).FullName
$nunit = (Get-ChildItem (Join-Path $libRoot "PackageCache") -Recurse -Filter "nunit.framework.dll" | Select-Object -First 1).FullName

if (-not $newtonsoft -or -not $nunit) {
    throw "Failed to locate Newtonsoft.Json.dll or nunit.framework.dll under $libRoot\PackageCache"
}

Copy-Item $newtonsoft (Join-Path $out "Newtonsoft.Json.dll") -Force
Copy-Item $nunit (Join-Path $out "nunit.framework.dll") -Force

$refsCommon = @(
    "$mscorlibDir\mscorlib.dll",
    "$mscorlibDir\System.dll",
    "$mscorlibDir\System.Core.dll",
    "$mscorlibDir\Facades\netstandard.dll",
    "$out\Newtonsoft.Json.dll",
    "$engineDir\UnityEngine.dll",
    "$engineDir\UnityEngine.CoreModule.dll",
    "$engineDir\UnityEngine.ImageConversionModule.dll",
    "$engineDir\UnityEngine.TextRenderingModule.dll",
    "$engineDir\UnityEngine.TextCoreFontEngineModule.dll",
    "$engineDir\UnityEngine.TextCoreTextEngineModule.dll",
    "$engineDir\UnityEngine.AudioModule.dll",
    "$engineDir\UnityEngine.VideoModule.dll",
    "$engineDir\UnityEngine.AnimationModule.dll",
    "$engineDir\UnityEngine.UIModule.dll",
    "$engineDir\UnityEngine.InputLegacyModule.dll",
    "$engineDir\UnityEngine.AssetBundleModule.dll",
    "$engineDir\UnityEngine.UnityWebRequestModule.dll",
    "$engineDir\UnityEngine.UnityWebRequestAudioModule.dll",
    "$engineDir\UnityEngine.UnityWebRequestTextureModule.dll",
    "$engineDir\UnityEngine.JSONSerializeModule.dll",
    "$uiDir\UnityEngine.UI.dll",
    "$uiDir\Unity.TextMeshPro.dll"
) | Where-Object { Test-Path $_ }

function Invoke-Csc([string]$targetType, [string]$outFile, [string[]]$refs, [string[]]$files, [string[]]$defines = @()) {
    $argsList = @($csc, "-nologo", "-nostdlib+", "-noconfig", "-target:$targetType", "-langversion:9.0", "-out:$outFile")
    foreach ($d in $defines) { $argsList += "-define:$d" }
    foreach ($r in $refs) { $argsList += "-r:$r" }
    $argsList += $files
    & $dotnet @argsList
    if ($LASTEXITCODE -ne 0) {
        throw "Roslyn compile failed for $outFile (exit $LASTEXITCODE)"
    }
}

$coreFiles    = (Get-ChildItem -Recurse (Join-Path $proj "Assets\_Project\Scripts\Core") -Filter "*.cs").FullName
$dataFiles    = (Get-ChildItem -Recurse (Join-Path $proj "Assets\_Project\Scripts\Data") -Filter "*.cs").FullName
$runtimeFiles = (Get-ChildItem -Recurse (Join-Path $proj "Assets\_Project\Scripts\Runtime") -Filter "*.cs").FullName
$editorFiles  = (Get-ChildItem -Recurse (Join-Path $proj "Assets\_Project\Scripts\Editor") -Filter "*.cs").FullName
$testFiles    = (Get-ChildItem -Recurse (Join-Path $proj "Assets\_Project\Tests\EditMode") -Filter "*.cs").FullName

Invoke-Csc "library" "$out\Aoqi.Core.dll"    $refsCommon $coreFiles
Invoke-Csc "library" "$out\Aoqi.Data.dll"    ($refsCommon + "$out\Aoqi.Core.dll") $dataFiles
Invoke-Csc "library" "$out\Aoqi.Runtime.dll" ($refsCommon + @("$out\Aoqi.Core.dll", "$out\Aoqi.Data.dll")) $runtimeFiles @("UNITY_EDITOR")

$editorRefs = $refsCommon + @(
    "$out\Aoqi.Core.dll", "$out\Aoqi.Data.dll", "$out\Aoqi.Runtime.dll",
    "$managed\UnityEditor.dll", "$managed\UnityEditor.CoreModule.dll",
    "$managed\UnityEditor.GraphViewModule.dll", "$managed\UnityEditor.SceneManagementModule.dll",
    "$uiDir\UnityEditor.UI.dll",
    "$engineDir\UnityEngine.UIElementsModule.dll",
    "$engineDir\UnityEngine.SceneManagementModule.dll",
    "$engineDir\UnityEngine.IMGUIModule.dll"
) | Where-Object { Test-Path $_ }
Invoke-Csc "library" "$out\Aoqi.Editor.dll" $editorRefs $editorFiles @("UNITY_EDITOR")

$testRefs = $refsCommon + @("$out\Aoqi.Core.dll", "$out\Aoqi.Data.dll", "$out\Aoqi.Runtime.dll", "$out\Aoqi.Editor.dll", "$out\nunit.framework.dll")
Invoke-Csc "library" "$out\Aoqi.Tests.EditMode.dll" $testRefs $testFiles

# Build MonoRunner.exe if missing or outdated
$runnerSrc = Join-Path $scriptDir "MonoRunner.cs"
$runnerExe = Join-Path $out "MonoRunner.exe"
if (-not (Test-Path $runnerExe) -or ((Get-Item $runnerSrc).LastWriteTimeUtc -gt (Get-Item $runnerExe).LastWriteTimeUtc)) {
    Invoke-Csc "exe" $runnerExe @("$mscorlibDir\mscorlib.dll", "$mscorlibDir\System.dll", "$mscorlibDir\System.Core.dll", "$out\nunit.framework.dll") @($runnerSrc)
}

Write-Host "ALL 5 ASSEMBLIES COMPILED CLEAN (0 errors)"
Push-Location $proj
try {
    & $mono $runnerExe $out
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} finally {
    Pop-Location
}
