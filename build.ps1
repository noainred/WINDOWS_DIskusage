<#
.SYNOPSIS
    디스크 사용량 분석기를 빌드하고 publish 폴더에 실행 파일을 만든다.

.EXAMPLE
    ./build.ps1
    ./build.ps1 -SelfContained
#>
param(
    [switch]$SelfContained,
    [switch]$SkipTests,
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot

try {
    dotnet build DiskUsage.sln -c Release

    if (-not $SkipTests) {
        dotnet test tests/DiskUsage.Tests/DiskUsage.Tests.csproj -c Release --no-build
    }

    $selfContainedFlag = if ($SelfContained) { 'true' } else { 'false' }

    dotnet publish src/DiskUsage.App/DiskUsage.App.csproj -c Release -r $Runtime `
        --self-contained $selfContainedFlag -p:PublishSingleFile=true -o publish/gui

    dotnet publish src/DiskUsage.Cli/DiskUsage.Cli.csproj -c Release -r $Runtime `
        --self-contained $selfContainedFlag -p:PublishSingleFile=true -o publish/cli

    Write-Host ''
    Write-Host 'GUI : publish/gui/DiskUsageAnalyzer.exe'
    Write-Host 'CLI : publish/cli/diskusage.exe'
}
finally {
    Pop-Location
}
