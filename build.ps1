# Builds PortHawk.exe and PortHawk-Setup.exe on Windows.
# Requires Go 1.24 or newer (https://go.dev/dl/) — only for building; users need nothing.
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force build | Out-Null
$env:CGO_ENABLED = "0"
$env:GOOS = "windows"
$env:GOARCH = "amd64"

Write-Host "Generating icon, manifest and version resources..."
go run ./tools/mkres -o cmd/porthawk/rsrc_windows_amd64.syso -ico build/PortHawk.ico -name PortHawk -desc "PortHawk - FTP, FTPS and SFTP client" -file PortHawk.exe
go run ./tools/mkres -o cmd/setup/rsrc_windows_amd64.syso -name PortHawk -desc "PortHawk Setup" -file PortHawk-Setup.exe

Write-Host "Building PortHawk.exe..."
go build -trimpath -ldflags "-H windowsgui -s -w" -o build/PortHawk.exe ./cmd/porthawk

Write-Host "Building PortHawk-Setup.exe..."
Copy-Item build/PortHawk.exe cmd/setup/payload/PortHawk.exe -Force
go build -trimpath -ldflags "-H windowsgui -s -w" -o build/PortHawk-Setup.exe ./cmd/setup

Write-Host ""
Write-Host "Done:"
Get-ChildItem build/*.exe | Format-Table Name, Length
