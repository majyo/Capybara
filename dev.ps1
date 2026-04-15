param(
    [Parameter(Position = 0)]
    [ValidateSet("build", "run", "build_run")]
    [string]$Command = "build_run",

    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",

    [string]$Endpoint = "ws://127.0.0.1:5050/ws/chat",

    [string]$HealthUrl = "http://127.0.0.1:5050/health"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Net.Http

$RepoRoot = $PSScriptRoot
$SolutionPath = Join-Path $RepoRoot "Capybara.Chat.sln"
$NuGetConfigPath = Join-Path $RepoRoot "NuGet.Config"
$ServerProjectPath = Join-Path $RepoRoot "src\Capybara.Chat.Server\Capybara.Chat.Server.csproj"
$TuiProjectPath = Join-Path $RepoRoot "src\Capybara.Chat.Tui\Capybara.Chat.Tui.csproj"
$AppDataPath = Join-Path $RepoRoot ".appdata"
$DotnetHomePath = Join-Path $RepoRoot ".dotnet"
$NuGetPackagesPath = Join-Path $RepoRoot ".nuget\packages"
$RunLogDirectory = Join-Path $AppDataPath "run"
$ServerStdOutPath = Join-Path $RunLogDirectory "server.out.log"
$ServerStdErrPath = Join-Path $RunLogDirectory "server.err.log"
$HealthProbeClient = [System.Net.Http.HttpClient]::new()
$HealthProbeClient.Timeout = [TimeSpan]::FromSeconds(2)

function Get-EnvironmentSnapshot {
    return @{
        APPDATA = $env:APPDATA
        DOTNET_CLI_HOME = $env:DOTNET_CLI_HOME
        NUGET_PACKAGES = $env:NUGET_PACKAGES
        DOTNET_SKIP_FIRST_TIME_EXPERIENCE = $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE
    }
}

function Restore-Environment {
    param(
        [Parameter(Mandatory)]
        [hashtable]$Snapshot
    )

    foreach ($entry in $Snapshot.GetEnumerator()) {
        if ($null -eq $entry.Value) {
            Remove-Item -Path "Env:$($entry.Key)" -ErrorAction SilentlyContinue
            continue
        }

        Set-Item -Path "Env:$($entry.Key)" -Value $entry.Value
    }
}

function Initialize-LocalDotnetEnvironment {
    foreach ($path in @($AppDataPath, $DotnetHomePath, $NuGetPackagesPath, $RunLogDirectory)) {
        New-Item -ItemType Directory -Force -Path $path | Out-Null
    }

    $nuGetAppDataPath = Join-Path $AppDataPath "NuGet"
    New-Item -ItemType Directory -Force -Path $nuGetAppDataPath | Out-Null
    Copy-Item -LiteralPath $NuGetConfigPath -Destination (Join-Path $nuGetAppDataPath "NuGet.Config") -Force

    $env:APPDATA = $AppDataPath
    $env:DOTNET_CLI_HOME = $DotnetHomePath
    $env:NUGET_PACKAGES = $NuGetPackagesPath
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
}

function Invoke-Dotnet {
    param(
        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed: dotnet $($Arguments -join ' ')"
    }
}

function Invoke-Build {
    Write-Host "[build] Building solution ($Configuration)..."

    Invoke-Dotnet -Arguments @(
        "build",
        $SolutionPath,
        "-c", $Configuration,
        "/p:RestoreConfigFile=$NuGetConfigPath",
        "-m:1",
        "-nodereuse:false"
    )
}

function Assert-BuildArtifacts {
    $serverDllPath = Join-Path $RepoRoot "src\Capybara.Chat.Server\bin\$Configuration\net8.0\Capybara.Chat.Server.dll"
    $tuiDllPath = Join-Path $RepoRoot "src\Capybara.Chat.Tui\bin\$Configuration\net8.0\Capybara.Chat.Tui.dll"

    $missingPaths = @()
    foreach ($path in @($serverDllPath, $tuiDllPath)) {
        if (-not (Test-Path -LiteralPath $path)) {
            $missingPaths += $path
        }
    }

    if ($missingPaths.Count -gt 0) {
        $details = $missingPaths | ForEach-Object { " - $_" }
        throw @"
Build outputs were not found for configuration '$Configuration'.
Run '.\dev.ps1 build' or '.\dev.ps1 build_run' first.
Missing:
$($details -join [Environment]::NewLine)
"@
    }
}

function Show-ServerLogs {
    if (Test-Path -LiteralPath $ServerStdOutPath) {
        Write-Host "[run] Server stdout:"
        Get-Content -LiteralPath $ServerStdOutPath -Tail 30
    }

    if (Test-Path -LiteralPath $ServerStdErrPath) {
        $stderrContent = @(Get-Content -LiteralPath $ServerStdErrPath -Tail 30)
        if ($stderrContent.Count -gt 0) {
            Write-Host "[run] Server stderr:"
            $stderrContent
        }
    }
}

function Wait-ForServerReady {
    param(
        [Parameter(Mandatory)]
        [System.Diagnostics.Process]$Process,

        [int]$TimeoutSeconds = 20
    )

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)

    while ((Get-Date) -lt $deadline) {
        if ($Process.HasExited) {
            return $false
        }

        try {
            $response = $HealthProbeClient.GetAsync($HealthUrl).GetAwaiter().GetResult()
            if ($response.IsSuccessStatusCode) {
                return $true
            }
        }
        catch {
        }

        Start-Sleep -Milliseconds 500
    }

    return $false
}

function Invoke-Run {
    Assert-BuildArtifacts

    Set-Content -LiteralPath $ServerStdOutPath -Value ""
    Set-Content -LiteralPath $ServerStdErrPath -Value ""

    Write-Host "[run] Starting server..."
    $serverProcess = Start-Process `
        -FilePath "dotnet" `
        -ArgumentList @("run", "--no-build", "-c", $Configuration, "--project", $ServerProjectPath) `
        -WorkingDirectory $RepoRoot `
        -RedirectStandardOutput $ServerStdOutPath `
        -RedirectStandardError $ServerStdErrPath `
        -PassThru

    try {
        if (-not (Wait-ForServerReady -Process $serverProcess)) {
            Show-ServerLogs
            throw "Server failed to become ready at $HealthUrl."
        }

        Write-Host "[run] Server ready. Launching TUI..."

        Invoke-Dotnet -Arguments @(
            "run",
            "--no-build",
            "-c", $Configuration,
            "--project", $TuiProjectPath,
            "--",
            $Endpoint
        )
    }
    finally {
        if ($serverProcess -and -not $serverProcess.HasExited) {
            Write-Host "[run] Stopping server..."
            Stop-Process -Id $serverProcess.Id -Force
            $serverProcess.WaitForExit()
        }
    }
}

$environmentSnapshot = Get-EnvironmentSnapshot

Push-Location $RepoRoot
try {
    Initialize-LocalDotnetEnvironment

    switch ($Command) {
        "build" {
            Invoke-Build
        }
        "run" {
            Invoke-Run
        }
        "build_run" {
            Invoke-Build
            Invoke-Run
        }
        default {
            throw "Unsupported command: $Command"
        }
    }
}
finally {
    $HealthProbeClient.Dispose()
    Pop-Location
    Restore-Environment -Snapshot $environmentSnapshot
}
