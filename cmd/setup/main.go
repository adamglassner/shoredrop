// Command setup builds PortHawk-Setup.exe, a per-user installer that
// carries PortHawk.exe inside it. Build PortHawk.exe first and copy it to
// cmd/setup/payload/PortHawk.exe (the build scripts do this).
package main

import (
	_ "embed"

	"porthawk/internal/core"
	"porthawk/internal/ui"
)

//go:embed payload/PortHawk.exe
var payload []byte

func main() { ui.RunSetup(payload, core.AppVersion) }
