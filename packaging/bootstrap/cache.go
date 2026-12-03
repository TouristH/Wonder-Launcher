// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
package main

import (
	"archive/zip"
	"bytes"
	"compress/gzip"
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"strings"
)

func cachedApplication(parent string, status func(string)) (string, error) {
	hashFile, err := bundled.ReadFile("payload.sha256")
	if err != nil {
		return "", err
	}
	hash := strings.ToLower(strings.TrimSpace(string(hashFile)))
	if digest, err := hex.DecodeString(hash); err != nil || len(digest) != sha256.Size {
		return "", fmt.Errorf("内置程序的 SHA-256 格式无效")
	}
	materials, err := bundled.ReadFile("materials.zip")
	if err != nil {
		return "", err
	}
	archive, err := zip.NewReader(bytes.NewReader(materials), int64(len(materials)))
	if err != nil {
		return "", err
	}
	docHash := fmt.Sprintf("%x", sha256.Sum256(materials))
	dir := filepath.Join(parent, hash)
	app := filepath.Join(dir, appName)
	valid := func() bool {
		stamp, err := os.ReadFile(filepath.Join(dir, ".materials.sha256"))
		if err != nil || string(stamp) != docHash {
			return false
		}
		for _, entry := range archive.File {
			if entry.FileInfo().IsDir() {
				continue
			}
			path, err := archivePath(dir, entry.Name)
			if err != nil {
				return false
			}
			info, err := os.Lstat(path)
			if err != nil || !info.Mode().IsRegular() || uint64(info.Size()) != entry.UncompressedSize64 {
				return false
			}
		}
		input, err := os.Open(app)
		if err != nil {
			return false
		}
		defer input.Close()
		digest := sha256.New()
		_, err = io.Copy(digest, input)
		return err == nil && fmt.Sprintf("%x", digest.Sum(nil)) == hash
	}
	if valid() {
		return app, nil
	}
	if err := os.MkdirAll(parent, 0700); err != nil {
		return "", err
	}
	unlock, err := lockDirectory(parent, hash+".lock")
	if err != nil {
		return "", err
	}
	defer unlock()
	if valid() {
		return app, nil
	}
	status("正在准备 Wonder 应用、使用指南和许可…")
	stage, err := os.MkdirTemp(parent, ".app-")
	if err != nil {
		return "", err
	}
	defer os.RemoveAll(stage)
	packed, err := bundled.Open("payload.gz")
	if err != nil {
		return "", err
	}
	defer packed.Close()
	reader, err := gzip.NewReader(packed)
	if err != nil {
		return "", err
	}
	defer reader.Close()
	digest := sha256.New()
	if err := writeFile(filepath.Join(stage, appName), io.TeeReader(reader, digest), 0700); err != nil {
		return "", err
	}
	if fmt.Sprintf("%x", digest.Sum(nil)) != hash {
		return "", fmt.Errorf("内置程序 SHA-256 校验失败，请重新下载轻量版")
	}
	if err := unpackZip(archive, stage); err != nil {
		return "", err
	}
	if err := os.WriteFile(filepath.Join(stage, ".materials.sha256"), []byte(docHash), 0600); err != nil {
		return "", err
	}
	// A previous launch may have left a damaged cache. Restore it if publishing the replacement fails.
	old := stage + "-old"
	if err := os.Rename(dir, old); err != nil && !os.IsNotExist(err) {
		return "", err
	}
	if err := os.Rename(stage, dir); err != nil {
		if _, statErr := os.Stat(old); statErr == nil {
			if restoreErr := os.Rename(old, dir); restoreErr != nil {
				return "", fmt.Errorf("%w；原缓存保留在 %s", err, old)
			}
		}
		return "", err
	}
	_ = os.RemoveAll(old)
	return app, nil
}
