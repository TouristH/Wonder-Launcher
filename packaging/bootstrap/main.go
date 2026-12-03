// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
package main

import (
	"embed"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
)

// Generated in the publish staging directory from the same source snapshot.
//
//go:embed payload.gz payload.sha256 materials.zip
var bundled embed.FS

func main() {
	if err := run(); err != nil {
		if code, ok := err.(*exec.ExitError); ok {
			os.Exit(code.ExitCode())
		}
		showFailure(err.Error())
		os.Exit(1)
	}
}

func run() error {
	entry, err := os.Executable()
	if err != nil {
		return err
	}
	portable := filepath.Dir(entry)
	cache, err := os.UserCacheDir()
	if err != nil {
		return err
	}
	ui := newProgress()
	defer ui.close()
	status := func(message string) {
		fmt.Fprintln(os.Stderr, message)
		ui.show(message)
	}
	app, err := cachedApplication(filepath.Join(cache, "Wonder", "bootstrap"), status)
	if err != nil {
		return fmt.Errorf("准备 Wonder 应用失败：%w", err)
	}
	if len(os.Args) == 2 && os.Args[1] == "--show-licenses" {
		ui.close()
		return showMaterials(filepath.Dir(app))
	}
	install, err := privateRuntimePath()
	if err != nil {
		return err
	}
	root, err := resolveRuntime(runtimeCandidates(), install, status)
	if err != nil {
		return fmt.Errorf("准备 .NET 运行库失败：%w", err)
	}
	ui.close()
	cmd := exec.Command(app, os.Args[1:]...)
	cmd.Dir = portable
	for key, value := range map[string]string{"DOTNET_ROOT": root, "DOTNET_ROOT_X64": root, "WONDER_PORTABLE_ROOT": portable} {
		if err := os.Setenv(key, value); err != nil {
			return err
		}
	}
	cmd.Env = os.Environ()
	// Explorer can start a GUI program without inheritable console handles.
	if _, err := os.Stdin.Stat(); err == nil {
		cmd.Stdin = os.Stdin
	}
	if _, err := os.Stdout.Stat(); err == nil {
		cmd.Stdout = os.Stdout
	}
	if _, err := os.Stderr.Stat(); err == nil {
		cmd.Stderr = os.Stderr
	}
	return launch(cmd)
}
