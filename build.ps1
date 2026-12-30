$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$project = Join-Path $projectRoot 'src\LibreHardwareMonitor.ESP32\LibreHardwareMonitor.ESP32.csproj'
$appDirectory = Join-Path $projectRoot 'app'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$publishDirectory = Join-Path $tempRoot ('HardwareMonitorPublish-' + [guid]::NewGuid().ToString('N'))

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'No se encontró dotnet. Instala el SDK de .NET requerido por global.json.'
}
if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "No se encontró el proyecto: $project"
}

Push-Location -LiteralPath $projectRoot
try {
    New-Item -ItemType Directory -Path $publishDirectory | Out-Null
    $publishArguments = @(
        'publish', $project,
        '-c', 'Release',
        '-r', 'win-x64',
        '--self-contained', 'true',
        '-p:Esp32Build=true',
        '-p:PublishSingleFile=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true',
        '-p:EnableCompressionInSingleFile=true',
        '-o', $publishDirectory
    )

    & dotnet @publishArguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish falló con código $LASTEXITCODE."
    }

    $publishedExe = Join-Path $publishDirectory 'HardwareMonitorESP32.exe'
    if (-not (Test-Path -LiteralPath $publishedExe -PathType Leaf)) {
        throw "No se generó el ejecutable esperado: $publishedExe"
    }

    New-Item -ItemType Directory -Path $appDirectory -Force | Out-Null
    $destination = Join-Path $appDirectory 'HardwareMonitorESP32.exe'
    try {
        Copy-Item -LiteralPath $publishedExe -Destination $destination -Force
    }
    catch {
        throw "No se pudo copiar el ejecutable. Si está abierto, ciérralo y vuelve a compilar. $($_.Exception.Message)"
    }
    Write-Host "Ejecutable generado en $destination"
}
finally {
    Pop-Location
    $fullPublishPath = [IO.Path]::GetFullPath($publishDirectory)
    $parent = [IO.Path]::GetDirectoryName($fullPublishPath)
    $name = [IO.Path]::GetFileName($fullPublishPath)
    if ($parent -eq $tempRoot.TrimEnd('\', '/') -and
        $name -match '^HardwareMonitorPublish-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $fullPublishPath)) {
        Remove-Item -LiteralPath $fullPublishPath -Recurse -Force -ErrorAction SilentlyContinue
    }
}