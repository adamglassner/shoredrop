//go:build windows

package ui

var pMessageBoxW = user32.NewProc("MessageBoxW")

func showFatal(msg string) {
	pMessageBoxW.Call(0, up(msg), up("PortHawk"), 0x10)
}
