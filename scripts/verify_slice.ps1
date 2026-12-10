param(
    [switch]$RunUnity,
    [switch]$RunPlayMode,
    [switch]$CaptureFootage,
    [string]$UnityPath = "C:\Program Files\Unity\Hub\Editor\6000.3.19f1\Editor\Unity.exe"
)
$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Push-Location $RepoRoot
try {
    Write-Host "=== 1. Meta pairing and duplicate GUID check ==="
    $guids = @{}
    $dups = 0
    $missing = 0
    $orphans = 0
    $assetsRoot = Join-Path $RepoRoot "Assets"

    Get-ChildItem -Path $assetsRoot -Recurse -Force | Where-Object { -not $_.Name.StartsWith(".") } | ForEach-Object {
        if ($_.Extension -eq ".meta") {
            $target = $_.FullName.Substring(0, $_.FullName.Length - 5)
            if (-not (Test-Path -LiteralPath $target)) {
                Write-Error "Orphan meta: $($_.FullName)"
                $orphans++
            }
            $guidLine = Get-Content -LiteralPath $_.FullName -TotalCount 5 | Where-Object { $_ -match "^guid:\s*([0-9a-fA-F]{32})\s*$" } | Select-Object -First 1
            if ($guidLine -match "^guid:\s*([0-9a-fA-F]{32})\s*$") {
                $g = $Matches[1].ToLowerInvariant()
                if ($guids.ContainsKey($g)) {
                    Write-Host "DUPLICATE GUID $g : $($guids[$g]) AND $($_.FullName)" -ForegroundColor Red
                    $dups++
                } else {
                    $guids[$g] = $_.FullName
                }
            }
        } else {
            if (-not (Test-Path -LiteralPath ($_.FullName + ".meta"))) {
                Write-Host "MISSING META: $($_.FullName)" -ForegroundColor Red
                $missing++
            }
        }
    }
    if ($dups -gt 0 -or $missing -gt 0 -or $orphans -gt 0) {
        throw "Asset metadata gate failed: dups=$dups missing=$missing orphans=$orphans"
    }
    Write-Host "Meta gate passed: 0 duplicates, 0 missing, 0 orphans."

    Write-Host "=== 2. JSON schema check ==="
    foreach ($rel in @("Assets\DreamMachine\Data\media_manifest.json", "Assets\DreamMachine\Resources\appearances.json", "Assets\DreamMachine\Resources\family.json")) {
        $p = Join-Path $RepoRoot $rel
        if (Test-Path -LiteralPath $p) {
            $null = Get-Content -LiteralPath $p -Raw | ConvertFrom-Json
            Write-Host "JSON OK: $rel"
        }
    }

    Write-Host "=== 3. Headless .NET test suite ==="
    dotnet test dotnet/DreamMachine.Core.Tests -c Release --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE" }

    function Invoke-UnityTests([string]$Platform, [string]$ResultsName, [string]$LogName, [bool]$WithGraphics = $false) {
        if (-not (Test-Path -LiteralPath $UnityPath)) { throw "Unity Editor not found at $UnityPath" }
        $lockFile = Join-Path $RepoRoot "Temp\UnityLockfile"
        if (Test-Path -LiteralPath $lockFile) {
            throw "Cannot launch Unity batchmode $Platform tests while an active Unity Editor holds Temp\UnityLockfile. Close the open Unity Editor first (or run $Platform tests via Unity MCP)."
        }
        $logsDir = Join-Path $RepoRoot "Logs"
        New-Item -ItemType Directory -Force -Path $logsDir | Out-Null
        $resultsXml = Join-Path $logsDir $ResultsName
        $logFile = Join-Path $logsDir $LogName
        if (Test-Path -LiteralPath $resultsXml) { Remove-Item -LiteralPath $resultsXml -Force }
        $argsArr = @("-batchmode")
        if (-not $WithGraphics) { $argsArr += "-nographics" }
        $argsArr += @(
            "-projectPath", "`"$RepoRoot`"",
            "-runTests",
            "-testPlatform", $Platform,
            "-testResults", "`"$resultsXml`"",
            "-logFile", "`"$logFile`""
        )
        $argList = $argsArr -join " "
        $proc = Start-Process -FilePath $UnityPath -ArgumentList $argList -WindowStyle Hidden -PassThru
        $proc.WaitForExit()
        $unityExit = $proc.ExitCode
        if (-not (Test-Path -LiteralPath $resultsXml)) {
            throw "Unity $Platform tests failed to produce XML (exit $unityExit). See $logFile"
        }
        [xml]$xml = Get-Content -LiteralPath $resultsXml
        $run = $xml.'test-run'
        Write-Host ("Unity {0}: total={1} passed={2} failed={3} skipped={4} result={5} exit={6}" -f $Platform, $run.total, $run.passed, $run.failed, $run.skipped, $run.result, $unityExit)
        if ($unityExit -ne 0 -or [int]$run.failed -gt 0 -or [int]$run.total -eq 0) {
            throw "Unity $Platform reported failures or non-zero exit (exit=$unityExit, failed=$($run.failed), total=$($run.total)). See $resultsXml and $logFile"
        }
    }

    if ($RunUnity) {
        Write-Host "=== 4. Unity batchmode EditMode tests ==="
        Invoke-UnityTests -Platform "EditMode" -ResultsName "editmode-results.xml" -LogName "editmode-unity.log" -WithGraphics:$false
    }

    if ($RunPlayMode) {
        Write-Host "=== 5. Unity batchmode PlayMode tests ==="
        Invoke-UnityTests -Platform "PlayMode" -ResultsName "playmode-results.xml" -LogName "playmode-unity.log" -WithGraphics:$CaptureFootage
    }
}
finally {
    Pop-Location
}
