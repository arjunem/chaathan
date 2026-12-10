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
# Self-contained: the other PC doesn't need .NET installed.
dotnet publish $project -c Release -r win-x64 --self-contained -o $publish

dotnet vpk pack --packId Chaathan --packTitle Chaathan --packVersion $version `
    --packDir $publish --mainExe Chaathan.exe --icon src/Chaathan.App/Assets/chaathan.ico `
    --runtime win-x64 --outputDir releases --delta None

Write-Host "Installer: $(Resolve-Path releases/Chaathan-win-Setup.exe)"
