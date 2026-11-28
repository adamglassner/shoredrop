#!/bin/sh
# Cross-builds the Windows binaries from Linux or macOS. Requires Go 1.24+.
set -e
cd "$(dirname "$0")"
mkdir -p build
go run ./tools/mkres -o cmd/porthawk/rsrc_windows_amd64.syso -ico build/PortHawk.ico -name PortHawk -desc "PortHawk - FTP, FTPS and SFTP client" -file PortHawk.exe
go run ./tools/mkres -o cmd/setup/rsrc_windows_amd64.syso -name PortHawk -desc "PortHawk Setup" -file PortHawk-Setup.exe
export CGO_ENABLED=0 GOOS=windows GOARCH=amd64
go build -trimpath -ldflags "-H windowsgui -s -w" -o build/PortHawk.exe ./cmd/porthawk
cp build/PortHawk.exe cmd/setup/payload/PortHawk.exe
go build -trimpath -ldflags "-H windowsgui -s -w" -o build/PortHawk-Setup.exe ./cmd/setup
ls -l build/*.exe
