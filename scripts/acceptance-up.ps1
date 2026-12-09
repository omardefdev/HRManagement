#Requires -Version 5.1
<#
.SYNOPSIS
  Builds and starts the isolated Acceptance v2 stack.
#>
param(
    [switch]$SkipComposeUp,
    [switch]$NoBuild,
    # PLAN-66: the images and nothing else: the build job of the parallel Acceptance job starts no stack.
    [switch]$BuildOnly,
    [switch]$SkipLiveVerification,
    [switch]$RequireCleanBaseline,
    [switch]$UseLocalBaseImages,
    # PLAN-37: layer docker-compose.acceptance-prodlike.yml on every service (the stack that fails where production fails).
    [switch]$ProdLike,
    # PLAN-41: a thin name for the same switch, used by scripts/ci/acceptance-job.ps1.
    [ValidateSet("", "Lab", "ProdLike")][string]$Profile = "",
    # PLAN-41: the commit the images are labelled with; the default is HEAD. A changed tracked file adds -dirty.
    [string]$SourceSha = "",
    [string]$GatewayBaseUrl = $(if ($env:GATEWAY_BASE_URL) { $env:GATEWAY_BASE_URL } else { "http://localhost:6200" })
)

$ErrorActionPreference = "Stop"

# Windows PowerShell 5.1 turns the stderr of a native command into a terminating error under "Stop", so a missing image would end the script.
function Test-DockerImage([string]$Name) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        docker image inspect $Name *> $null
        return $LASTEXITCODE -eq 0
    }
    finally { $ErrorActionPreference = $previous }
}

if ($Profile -eq "ProdLike") { $ProdLike = $true }
# PLAN-33: Windows PowerShell 5.1 prefixes text piped to native commands with a UTF-8 BOM, which kcadm rejects
# ("Not a valid JSON document - Unexpected character (code 65279)") in sync-keycloak-dev-realm.ps1 (PLAN-30 guide).
if ($PSVersionTable.PSVersion.Major -lt 6) {
    $utf8NoBom = New-Object System.Text.UTF8Encoding $false
    [Console]::InputEncoding = $utf8NoBom
    [Console]::OutputEncoding = $utf8NoBom
    $OutputEncoding = $utf8NoBom
}
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$projectName = "hrm-acceptance"
$env:COMPOSE_PROJECT_NAME = $projectName
$env:GATEWAY_BASE_URL = $GatewayBaseUrl
$env:KEYCLOAK_BASE_URL = "http://localhost:6388"
$env:POSTGRES_HOST = "localhost"
$env:POSTGRES_PORT = "6433"

Write-Host "== Preparing the canonical Acceptance v2 Keycloak realm =="
& "$PSScriptRoot/prepare-keycloak-import.ps1" -Profile Acceptance
. "$PSScriptRoot/acceptance-local-env.ps1"
Import-AcceptanceLocalEnvironment -RepoRoot $root

$composeFiles = @(
    "docker-compose.yml",
    "docker-compose.services.yml",
    "docker-compose.dev-profiles.yml",
    "docker-compose.full-stack-gateway.yml",
    "docker-compose.acceptance.yml"
)
if ($ProdLike) {
    $composeFiles += "docker-compose.acceptance-prodlike.yml"
    Write-Host "== Prod-like profile: docker-compose.acceptance-prodlike.yml on every service =="
}
# PLAN-69 (P-9): the stack's env file: the developer .env, the acceptance credentials and every role, broker and portal key the
# files require, generated here (names printed, values never). Every application connects as its *_app role after hrm-bootstrap.
$stackEnvFile = Write-AcceptanceStackEnvFile -RepoRoot $root -ComposeFiles $composeFiles
$composeArgs = @(Get-AcceptanceComposeEnvArgs -RepoRoot $root) + @($composeFiles | ForEach-Object { "-f", $_ })

Write-Host "== Validating isolated Compose configuration =="
docker compose -p $projectName @composeArgs --profile full-stack config --quiet
if ($LASTEXITCODE -ne 0) { throw "Acceptance Compose configuration is invalid." }

if (-not $SkipComposeUp) {
    if (-not $NoBuild) {
        Write-Host "== Building all Acceptance v2 services from the current source =="
        # PLAN-35: docker/DotnetService.Dockerfile copies docker/build-manifest/ (gitignored, BLD-002); a clean checkout
        # (CI runner) has none, so generate it as dev-profile-up.ps1 does.
        & "$PSScriptRoot/docker-generate-build-manifest.ps1" -RepoRoot $root

        # PLAN-41: every service image carries the commit it was built from (org.opencontainers.image.revision).
        if ([string]::IsNullOrWhiteSpace($SourceSha)) { $SourceSha = (git rev-parse HEAD).Trim() }
        git diff --quiet HEAD --
        $env:SOURCE_SHA = if ($LASTEXITCODE -eq 0) { $SourceSha } else { "$SourceSha-dirty" }
        Write-Host "== Image source revision: $env:SOURCE_SHA =="

        $buildArgs = @("build")
        $mcrDnsAvailable = $false
        try {
            $mcrDnsAvailable = [System.Net.Dns]::GetHostAddresses("mcr.microsoft.com").Count -gt 0
        }
        catch {
            $mcrDnsAvailable = $false
        }

        $sdkImage = "mcr.microsoft.com/dotnet/sdk:10.0.400"
        $runtimeSource = "$projectName-hr-gateway:latest"
        $localSdk = "hrm-local-dotnet-sdk:10.0.400"
        $localRuntime = "hrm-local-dotnet-runtime:10.0"
        $hasLocalSdk = Test-DockerImage $localSdk
        $hasLocalRuntime = Test-DockerImage $localRuntime

        # A cached runtime already contains curl/Kerberos. Reusing it avoids fourteen
        # identical apt downloads while every service is still published from source.
        if ($UseLocalBaseImages -or ($hasLocalSdk -and $hasLocalRuntime) -or -not $mcrDnsAvailable) {
            if (-not ($hasLocalSdk -and $hasLocalRuntime)) {
                $hasSdkSource = Test-DockerImage $sdkImage
                $hasRuntimeSource = Test-DockerImage $runtimeSource
                if (-not ($hasSdkSource -and $hasRuntimeSource)) {
                    throw "Local Acceptance SDK/runtime base images do not exist and the remote base cannot be bootstrapped. Restore connectivity once to create them."
                }

                docker tag $sdkImage $localSdk
                docker tag $runtimeSource $localRuntime
            }

            $buildArgs += @(
                "--build-arg", "SDK_BASE_IMAGE=$localSdk",
                "--build-arg", "RUNTIME_BASE_IMAGE=$localRuntime",
                "--build-arg", "REUSE_LOCAL_RUNTIME_BASE=true"
            )
            Write-Host "Using the verified local .NET base layers for this Acceptance build."
        }

        # PLAN-41 (P-1): Docker Desktop builds one image at a time (concurrent builds lost NuGet cache entries, PLAN-37);
        # the Linux runner builds them together.
        if ($env:OS -eq "Windows_NT") {
            $config = docker compose -p $projectName @composeArgs --profile full-stack config --format json | ConvertFrom-Json
            $buildable = @($config.services.PSObject.Properties | Where-Object { $null -ne $_.Value.build } | ForEach-Object { $_.Name })
            foreach ($service in $buildable) {
                docker compose -p $projectName @composeArgs --profile full-stack @buildArgs $service
                if ($LASTEXITCODE -ne 0) { throw "Acceptance image build of $service failed with exit code $LASTEXITCODE" }
            }
        }
        else {
            docker compose -p $projectName @composeArgs --profile full-stack @buildArgs
            if ($LASTEXITCODE -ne 0) {
                throw "Acceptance image build failed with exit code $LASTEXITCODE"
            }
        }
    }

    # PLAN-69 (P-9): hrm-bootstrap runs the migrator image on every acceptance stack (built with the services unless -NoBuild).
    if (-not $NoBuild) {
        docker build -f docker/Migrator.Dockerfile -t hr-migrate:local --build-arg BUILDKIT_SYNTAX=docker/dockerfile:1.19 --build-arg "SOURCE_SHA=$env:SOURCE_SHA" .
        if ($LASTEXITCODE -ne 0) { throw "hr-migrate build failed with exit code $LASTEXITCODE" }
    }
    elseif (-not (Test-DockerImage "hr-migrate:local")) {
        throw "The migrator image hr-migrate:local (hrm-bootstrap) is missing: build it (docker/Migrator.Dockerfile) or run without -NoBuild."
    }

    if ($BuildOnly) {
        Write-Host "Acceptance v2 images are built."
        exit 0
    }

    # Named volumes are created as root-owned on a clean Docker host. Prepare
    # the shared key ring before non-root ASP.NET containers attempt to write it.
    $dataProtectionVolume = "${projectName}_acceptance_data_protection"
    docker volume create $dataProtectionVolume | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Could not create the Acceptance Data Protection volume."
    }
    docker run --rm --user 0:0 --entrypoint sh `
        -v "${dataProtectionVolume}:/var/hrm/dpkeys" `
        "${projectName}-hr-gateway:latest" `
        -c "mkdir -p /var/hrm/dpkeys && chown -R 1654:1654 /var/hrm/dpkeys"
    if ($LASTEXITCODE -ne 0) {
        throw "Could not prepare ownership of the Acceptance Data Protection volume."
    }

    # PLAN-33 (decision 6): File.Storage runs on its Local provider in acceptance (the pinned MinIO image can no longer
    # be pulled); its object root is a named volume the non-root app user must own.
    $fileStorageVolume = "${projectName}_acceptance_file_storage"
    docker volume create $fileStorageVolume | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Could not create the Acceptance File.Storage volume."
    }
    docker run --rm --user 0:0 --entrypoint sh `
        -v "${fileStorageVolume}:/var/hrm/file-storage" `
        "${projectName}-hr-gateway:latest" `
        -c "mkdir -p /var/hrm/file-storage && chown -R 1654:1654 /var/hrm/file-storage"
    if ($LASTEXITCODE -ne 0) {
        throw "Could not prepare ownership of the Acceptance File.Storage volume."
    }

    # PLAN-30 (COM-030): host folder of the candidate notification FileDrop (bind-mounted into hr-core-web). Create it
    # before compose does (as root) and let the non-root app user (1654) write it; a no-op on Docker Desktop for Windows.
    $candidateNotifications = Join-Path $root "artifacts/acceptance/candidate-notifications"
    New-Item -ItemType Directory -Force -Path $candidateNotifications | Out-Null
    docker run --rm --user 0:0 --entrypoint sh `
        -v "${candidateNotifications}:/var/hrm/candidate-notifications" `
        "${projectName}-hr-gateway:latest" `
        -c "chown 1654:1654 /var/hrm/candidate-notifications && chmod 0775 /var/hrm/candidate-notifications"
    if ($LASTEXITCODE -ne 0) {
        throw "Could not prepare the candidate notification FileDrop folder."
    }

    # PLAN-35: the postgresql healthcheck (pg_isready over the Unix socket) passes while the image runs its init
    # scripts on a temporary socket-only server that then restarts; services started in that window can keep running
    # without their migrations (HTTP 500, run 41119397846). Start PostgreSQL first and wait until it answers over TCP.
    docker compose -p $projectName @composeArgs --profile full-stack up -d --no-build postgresql
    if ($LASTEXITCODE -ne 0) { throw "Could not start the Acceptance PostgreSQL." }
    $postgresReady = $false
    for ($i = 1; $i -le 90; $i++) {
        docker compose -p $projectName @composeArgs --profile full-stack exec -T postgresql sh -c 'pg_isready -h 127.0.0.1 -U $POSTGRES_USER -d postgres' | Out-Null
        if ($LASTEXITCODE -eq 0) { $postgresReady = $true; break }
        Start-Sleep -Seconds 2
    }
    if (-not $postgresReady) { throw "Acceptance PostgreSQL did not accept TCP connections." }

    Write-Host "== Starting hrm-acceptance with Seed__Profile=Acceptance =="
    $upArgs = @("up", "-d", "--wait", "--no-build")
    docker compose -p $projectName @composeArgs --profile full-stack @upArgs
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose up failed with exit code $LASTEXITCODE"
    }
}

$keycloakContainer = (docker compose -p $projectName @composeArgs ps -q keycloak).Trim()
if ([string]::IsNullOrWhiteSpace($keycloakContainer)) {
    throw "Acceptance Keycloak container is not running."
}

Write-Host "== Syncing Keycloak service clients and scopes =="
# PLAN-42 (P-6): the generated secret of the services; the default of that script is the old lab value.
& "$PSScriptRoot/sync-keycloak-dev-realm.ps1" -ContainerName $keycloakContainer -SvcSecret $env:ACCEPTANCE_SVC_CLIENT_SECRET

Write-Host "== Applying PostgreSQL per-service roles by Compose service name =="
docker compose -p $projectName @composeArgs exec -T postgresql bash /docker-entrypoint-initdb.d/02-init-service-roles.sh
if ($LASTEXITCODE -ne 0) { throw "PostgreSQL service-role initialization failed." }

if (-not $SkipLiveVerification) {
    Write-Host "== Verifying gateway and all fourteen services =="
    & "$PSScriptRoot/verify-staging-stack.ps1" -GatewayBaseUrl $GatewayBaseUrl
    if (Test-Path "$PSScriptRoot/acceptance-verify.ps1") {
        $verificationParameters = @{
            ComposeProjectName = $projectName
        }
        if (-not $RequireCleanBaseline) {
            $verificationParameters.OperationalRun = $true
        }

        if ($PSVersionTable.PSVersion.Major -ge 7) {
            & "$PSScriptRoot/acceptance-verify.ps1" @verificationParameters
            if ($LASTEXITCODE -ne 0) {
                throw "Acceptance verification failed with exit code $LASTEXITCODE"
            }
        }
        else {
            $pwsh = Get-Command pwsh -ErrorAction SilentlyContinue
            if ($null -eq $pwsh) {
                throw "Acceptance verification requires PowerShell 7. Install pwsh or run acceptance-up.ps1 with -SkipLiveVerification."
            }
            Write-Host "== Running Acceptance verification with PowerShell 7 =="
            $verificationArguments = @(
                "-NoProfile",
                "-File", "$PSScriptRoot/acceptance-verify.ps1",
                "-ComposeProjectName", $projectName
            )
            if (-not $RequireCleanBaseline) {
                $verificationArguments += "-OperationalRun"
            }
            & $pwsh.Source @verificationArguments
            if ($LASTEXITCODE -ne 0) {
                throw "Acceptance verification failed with exit code $LASTEXITCODE"
            }
        }
    }
}

Write-Host "Acceptance v2 is ready."
Write-Host "Gateway: $GatewayBaseUrl"
Write-Host "Keycloak: http://localhost:6388"
Write-Host "Local account guide: $root\.acceptance\accounts.local.md"
Write-Host "Run tests with: pwsh scripts/acceptance-run-all.ps1"
