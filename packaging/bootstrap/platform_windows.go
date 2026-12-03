// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
package main

import (
	"archive/zip"
	"debug/pe"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"syscall"
	"unsafe"
)

const appName, hostName = "Wonder.Desktop.exe", "dotnet.exe"
const runtimeURL = "https://builds.dotnet.microsoft.com/dotnet/Runtime/10.0.15/dotnet-runtime-10.0.15-win-x64.zip"
const runtimeSHA512 = "06f0bedd59ae4ac722ada805a6d6bbf605bcdc790c71f59b7003878072902b5cde5dec8c40c0baa81192660d4748e9d79afdbdcb0c0ea9d6b821d0a044c4c6dd"

func wide(s string) *uint16 { value, _ := syscall.UTF16PtrFromString(s); return value }
func privateRuntimePath() (string, error) {
	data, err := os.UserCacheDir()
	if err != nil {
		return "", err
	}
	return filepath.Join(data, "Wonder", "dotnet", "x64", runtimeVersion), nil
}
func systemRuntimePaths() []string {
	var paths []string
	// .NET registration may live in the 32-bit registry view even for x64 installations.
	for _, view := range []uint32{syscall.KEY_WOW64_32KEY, syscall.KEY_WOW64_64KEY} {
		var key syscall.Handle
		if syscall.RegOpenKeyEx(syscall.HKEY_LOCAL_MACHINE, wide(`SOFTWARE\dotnet\Setup\InstalledVersions\x64`), 0, syscall.KEY_QUERY_VALUE|view, &key) != nil {
			continue
		}
		buf := make([]uint16, 32768)
		size := uint32(len(buf) * 2)
		var typ uint32
		err := syscall.RegQueryValueEx(key, wide("InstallLocation"), nil, &typ, (*byte)(unsafe.Pointer(&buf[0])), &size)
		syscall.RegCloseKey(key)
		if err == nil && typ == syscall.REG_SZ {
			paths = append(paths, syscall.UTF16ToString(buf))
		}
	}
	if pf := os.Getenv("ProgramFiles"); pf != "" {
		paths = append(paths, filepath.Join(pf, "dotnet"))
	}
	return paths
}
func isX64Host(path string) bool {
	f, err := pe.Open(path)
	if err != nil {
		return false
	}
	defer f.Close()
	return f.Machine == pe.IMAGE_FILE_MACHINE_AMD64
}
func backgroundCommand(cmd *exec.Cmd) { cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true} }
func launch(cmd *exec.Cmd) error      { return cmd.Run() }

var lockFileEx = syscall.NewLazyDLL("kernel32.dll").NewProc("LockFileEx")

func lockDirectory(parent, name string) (func(), error) {
	file, err := os.OpenFile(filepath.Join(parent, name), os.O_CREATE|os.O_RDWR, 0600)
	if err != nil {
		return nil, err
	}
	var position syscall.Overlapped
	ok, _, err := lockFileEx.Call(file.Fd(), 2, 0, 1, 0, uintptr(unsafe.Pointer(&position)))
	if ok == 0 {
		file.Close()
		return nil, err
	}
	return func() { file.Close() }, nil
}
func unpackRuntime(path, root string) error {
	archive, err := zip.OpenReader(path)
	if err != nil {
		return err
	}
	defer archive.Close()
	return unpackZip(&archive.Reader, root)
}
func showMaterials(dir string) error {
	fmt.Println(dir)
	return exec.Command(filepath.Join(os.Getenv("SystemRoot"), "explorer.exe"), dir).Start()
}
