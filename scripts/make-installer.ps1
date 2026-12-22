# Builds the Chaathan installer into .\releases (Chaathan-win-Setup.exe).
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location (Split-Path $PSScriptRoot -Parent)

$project = 'src/Chaathan.App/Chaathan.App.csproj'
$publish = 'artifacts/publish'
$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version | Where-Object { $_ }

dotnet tool restore
dotnet test

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
# Framework-dependent: the app is ~5 MB instead of ~137 MB with its own copy of .NET.
# Setup installs the shared .NET 10 Desktop Runtime first on a PC that doesn't have it.
dotnet publish $project -c Release -r win-x64 --self-contained false -o $publish

dotnet vpk pack --packId Chaathan --packTitle Chaathan --packVersion $version `
    --packDir $publish --mainExe Chaathan.exe --icon src/Chaathan.App/Assets/chaathan.ico `
    --runtime win-x64 --framework net10-x64-desktop --outputDir releases --delta None

Write-Host "Installer: $(Resolve-Path releases/Chaathan-win-Setup.exe)"
