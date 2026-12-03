// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
package main

import (
	"fmt"
	"os"
	"runtime"
	"syscall"
	"time"
	"unsafe"
)

var user32 = syscall.NewLazyDLL("user32.dll")
var createWindow = user32.NewProc("CreateWindowExW")
var setText = user32.NewProc("SetWindowTextW")
var destroyWindow = user32.NewProc("DestroyWindow")
var peekMessage = user32.NewProc("PeekMessageW")
var translateMessage = user32.NewProc("TranslateMessage")
var dispatchMessage = user32.NewProc("DispatchMessageW")
var screenMetric = user32.NewProc("GetSystemMetrics")

type winMessage struct {
	Window         uintptr
	Message        uint32
	WParam, LParam uintptr
	Time           uint32
	X, Y           int32
	Private        uint32
}

type progress struct {
	updates chan string
	done    chan struct{}
}

func newProgress() *progress { return &progress{} }
func (p *progress) show(message string) {
	if p.updates == nil {
		p.updates = make(chan string, 1)
		p.done = make(chan struct{})
		go progressWindow(p.updates, p.done)
	}
	p.updates <- message
}
func (p *progress) close() {
	if p.updates != nil {
		close(p.updates)
		<-p.done
		p.updates = nil
	}
}

func progressWindow(updates <-chan string, done chan<- struct{}) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()
	defer close(done)
	const width, height = 460, 125
	x, _, _ := screenMetric.Call(0)
	y, _, _ := screenMetric.Call(1)
	caption := wide("Wonder Launcher")
	class := wide("STATIC")
	window, _, _ := createWindow.Call(0, uintptr(unsafe.Pointer(class)), uintptr(unsafe.Pointer(caption)),
		0x80c00000|0x10000000, (x-width)/2, (y-height)/2, width, height, 0, 0, 0, 0)
	var label uintptr
	if window != 0 {
		defer destroyWindow.Call(window)
		label, _, _ = createWindow.Call(0, uintptr(unsafe.Pointer(class)), 0,
			0x40000000|0x10000000|1|0x200, 8, 4, width-32, height-51, window, 0, 0, 0)
	}
	tick := time.NewTicker(50 * time.Millisecond)
	defer tick.Stop()
	for {
		select {
		case text, ok := <-updates:
			if !ok {
				return
			}
			if label != 0 {
				setText.Call(label, uintptr(unsafe.Pointer(wide(text))))
			}
		case <-tick.C:
		}
		var msg winMessage
		for {
			found, _, _ := peekMessage.Call(uintptr(unsafe.Pointer(&msg)), 0, 0, 0, 1)
			if found == 0 {
				break
			}
			translateMessage.Call(uintptr(unsafe.Pointer(&msg)))
			dispatchMessage.Call(uintptr(unsafe.Pointer(&msg)))
		}
	}
}
func showFailure(message string) {
	fmt.Fprintln(os.Stderr, message)
	user32.NewProc("MessageBoxW").Call(0, uintptr(unsafe.Pointer(wide(message))), uintptr(unsafe.Pointer(wide("Wonder Launcher"))), 0x10)
}
