$repoRoot = Resolve-Path "$PSScriptRoot\..\.."
Set-Location $repoRoot

Write-Host "Repository root detected: $((Get-Location).Path)" -ForegroundColor DarkGray

# Target architecture: "Mongo", "Redis", or "Sql"
$architecture = "Redis"

# Available scenarios: "read", "textsearch", "put", "patch", "write", "mixed", "checkout", "consistency"
$scenarios = @("textsearch")
$runsPerScenario = 5
$readOnlyScenarios = @("read", "textsearch")

switch ($architecture.Trim().ToLowerInvariant()) {
    "redis"   { $normalizedArch = "Redis" }
    "mongo"   { $normalizedArch = "Mongo" }
    "mongodb" { $normalizedArch = "Mongo" }
    "sql"     { $normalizedArch = "Sql" }
    "mssql"   { $normalizedArch = "Sql" }
    default {
        Write-Host "ERROR: Invalid architecture '$architecture'. Expected 'Mongo', 'Redis', or 'Sql'." -ForegroundColor Red
        exit 1
    }
}

$env:ARCHITECTURE_MODE = $normalizedArch
Write-Host "Target architecture set to: $normalizedArch (ARCHITECTURE_MODE=$($env:ARCHITECTURE_MODE))" -ForegroundColor Magenta

Write-Host "Building fresh API image..." -ForegroundColor Cyan
docker compose build licensenexus.api

foreach ($scenario in $scenarios) {
    $isReadOnly = $readOnlyScenarios -contains $scenario.ToLowerInvariant()

    for ($run = 1; $run -le $runsPerScenario; $run++) {
        Write-Host "=====================================================" -ForegroundColor Cyan
        Write-Host " Preparing clean baseline for: $scenario (Run $run of $runsPerScenario)" -ForegroundColor Cyan
        Write-Host "=====================================================" -ForegroundColor Cyan
        
        Write-Host "Recreating API container (removing old instance)..."
        docker compose rm -sf licensenexus.api
        
        Write-Host "Flushing Redis and Mongo databases..."
        docker exec licensenexus_redis redis-cli FLUSHALL
        # docker exec licensenexus_mongo mongosh LicenseNexus_Mongo --eval "db.dropDatabase()"

        # Write-Host "Restarting Database containers to clear RAM caches..." -ForegroundColor Magenta
        # docker compose restart mssql mongo redis
        
        $shouldSeed = ($run -eq 1) -or (-not $isReadOnly)
        if ($shouldSeed) {
            Write-Host "Seeding baseline data (Run $run/$runsPerScenario)..."
            Set-Location ".\LicenseNexus.DataSeeder"
            dotnet run -c Release
            Set-Location $repoRoot
        } else {
            Write-Host "Skipping DataSeeder for read-only scenario '$scenario' (Run $run/$runsPerScenario)..." -ForegroundColor DarkGray
        }
        
        Write-Host "Starting fresh API container..."
        docker compose up -d --no-deps licensenexus.api

        $timeoutSeconds = 300
        $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
        $isReady = $false

        Write-Host "Waiting for container to report readiness..." -ForegroundColor Yellow

        while ($stopwatch.Elapsed.TotalSeconds -lt $timeoutSeconds) {
            try {
                $response = Invoke-WebRequest -Uri "http://localhost:5000/api/currency" -UseBasicParsing -TimeoutSec 2 -ErrorAction Stop
                if ($response.StatusCode -eq 200) {
                    $isReady = $true
                    break
                }
            } catch {
                
            }
            Start-Sleep -Seconds 2
        }

        $stopwatch.Stop()

        if ($isReady) {
            Write-Host "API and databases are fully ready! (Took $($stopwatch.Elapsed.ToString("mm\:ss")))" -ForegroundColor Green
        } else {
            Write-Host "TIMEOUT ERROR: API did not start within $timeoutSeconds seconds!" -ForegroundColor Red
            exit 1
        }
        
        Write-Host "Waiting for 30s..."
        Start-Sleep -Seconds 30
        
        Write-Host ">>> RUNNING SCENARIO: $scenario [$normalizedArch] (Run $run of $runsPerScenario) <<<" -ForegroundColor Green
        Set-Location ".\LicenseNexus.LoadTests"
        dotnet run -c Release -- $scenario $normalizedArch
        Set-Location $repoRoot
        # Cooldown for resource release and CSV metrics export is now handled inside LicenseNexus.LoadTests/Program.cs
    }
}

Write-Host "All load tests completed!" -ForegroundColor Green