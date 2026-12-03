// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
package main

import (
	"archive/tar"
	"compress/gzip"
	"debug/elf"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"syscall"
)

const appName, hostName = "Wonder.Desktop", "dotnet"
const runtimeURL = "https://builds.dotnet.microsoft.com/dotnet/Runtime/10.0.15/dotnet-runtime-10.0.15-linux-x64.tar.gz"
const runtimeSHA512 = "a90177d75bc891f71aa814dde3bcf76a356f5a506824669f1891754457954a3d13b72f3ca04c98fa0fe588514a5a781f8a87b17930ee802105c14f9edb28318a"

func privateRuntimePath() (string, error) {
	data := os.Getenv("XDG_DATA_HOME")
	if !filepath.IsAbs(data) {
		home, err := os.UserHomeDir()
		if err != nil {
			return "", err
		}
		data = filepath.Join(home, ".local", "share")
	}
	return filepath.Join(data, "Wonder", "dotnet", "x64", runtimeVersion), nil
}
func systemRuntimePaths() []string {
	var paths []string
	for _, registration := range []string{"/etc/dotnet/install_location_x64", "/etc/dotnet/install_location"} {
		if value, err := os.ReadFile(registration); err == nil {
			paths = append(paths, strings.TrimSpace(strings.SplitN(string(value), "\n", 2)[0]))
		}
	}
	return append(paths, "/usr/share/dotnet", "/usr/lib/dotnet", "/usr/local/share/dotnet")
}
func isX64Host(path string) bool {
	file, err := elf.Open(path)
	if err != nil {
		return false
	}
	defer file.Close()
	return file.Class == elf.ELFCLASS64 && file.Machine == elf.EM_X86_64
}
func backgroundCommand(cmd *exec.Cmd) {}
func launch(cmd *exec.Cmd) error {
	if err := os.Chdir(cmd.Dir); err != nil {
		return err
	}
	return syscall.Exec(cmd.Path, cmd.Args, cmd.Env)
}
func lockDirectory(parent, name string) (func(), error) {
	file, err := os.OpenFile(filepath.Join(parent, name), os.O_CREATE|os.O_RDWR, 0600)
	if err != nil {
		return nil, err
	}
	if err = syscall.Flock(int(file.Fd()), syscall.LOCK_EX); err != nil {
		file.Close()
		return nil, err
	}
	return func() { file.Close() }, nil
}
func unpackRuntime(path, root string) error {
	file, err := os.Open(path)
	if err != nil {
		return err
	}
	defer file.Close()
	gz, err := gzip.NewReader(file)
	if err != nil {
		return err
	}
	defer gz.Close()
	r := tar.NewReader(gz)
	for {
		header, err := r.Next()
		if err == io.EOF {
			return nil
		}
		if err != nil {
			return err
		}
		dest, err := archivePath(root, header.Name)
		if err != nil {
			return err
		}
		switch header.Typeflag {
		case tar.TypeDir:
			err = os.MkdirAll(dest, 0700)
		case tar.TypeReg, tar.TypeRegA:
			mode := os.FileMode(0600)
			if header.Mode&0111 != 0 {
				mode = 0700
			}
			err = writeFile(dest, r, mode)
		default:
			return fmt.Errorf("微软运行库包含不支持的文件类型：%s", header.Name)
		}
		if err != nil {
			return err
		}
	}
}

func graphical() bool { return os.Getenv("DISPLAY") != "" || os.Getenv("WAYLAND_DISPLAY") != "" }
func terminal() bool {
	stat, err := os.Stdout.Stat()
	return err == nil && stat.Mode()&os.ModeCharDevice != 0 && os.Getenv("TERM") != ""
}

type progress struct {
	tried   bool
	process *exec.Cmd
	input   io.WriteCloser
}

func newProgress() *progress { return &progress{} }
func (p *progress) show(message string) {
	if !p.tried {
		p.tried = true
		if !graphical() || terminal() {
			return
		}
		if path, err := exec.LookPath("zenity"); err == nil {
			cmd := exec.Command(path, "--progress", "--title=Wonder Launcher", "--text="+message, "--pulsate", "--auto-close", "--no-cancel")
			in, err := cmd.StdinPipe()
			if err == nil && cmd.Start() == nil {
				p.process = cmd
				p.input = in
			}
		}
		if p.process == nil {
			var cmd *exec.Cmd
			if path, err := exec.LookPath("kdialog"); err == nil {
				cmd = exec.Command(path, "--title", "Wonder Launcher", "--passivepopup", message, "300")
			} else if path, err := exec.LookPath("xmessage"); err == nil {
				cmd = exec.Command(path, "-center", "-title", "Wonder Launcher", "-buttons", "", message+"\n正在准备应用和所需的运行库，请稍候。")
			} else if path, err := exec.LookPath("notify-send"); err == nil {
				cmd = exec.Command(path, "Wonder Launcher", message)
			}
			if cmd != nil && cmd.Start() == nil {
				p.process = cmd
			}
		}
	}
	if p.input != nil {
		fmt.Fprintln(p.input, "#"+message)
	}
}
func (p *progress) close() {
	if p.input != nil {
		p.input.Close()
		p.input = nil
	}
	if p.process != nil {
		p.process.Process.Kill()
		p.process.Wait()
		p.process = nil
	}
}
func showFailure(message string) {
	fmt.Fprintln(os.Stderr, message)
	if !graphical() {
		return
	}
	for _, candidate := range [][]string{{"zenity", "--error", "--title=Wonder Launcher", "--text=" + message}, {"kdialog", "--title", "Wonder Launcher", "--error", message}, {"xmessage", "-center", "-title", "Wonder Launcher", message}, {"notify-send", "Wonder Launcher", message}} {
		if path, err := exec.LookPath(candidate[0]); err == nil && exec.Command(path, candidate[1:]...).Run() == nil {
			return
		}
	}
}
func showMaterials(dir string) error {
	fmt.Println(dir)
	if !graphical() || terminal() {
		return nil
	}
	if open, err := exec.LookPath("xdg-open"); err == nil {
		return exec.Command(open, dir).Run()
	}
	showFailure("使用指南和许可位置：" + dir)
	return nil
}
