// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
package main

import (
	"archive/zip"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"strings"
)

func archivePath(root, name string) (string, error) {
	if strings.ContainsAny(name, "\\:\x00") || !filepath.IsLocal(filepath.FromSlash(name)) {
		return "", fmt.Errorf("归档路径无效：%s", name)
	}
	return filepath.Join(root, filepath.FromSlash(name)), nil
}

func writeFile(path string, data io.Reader, mode os.FileMode) error {
	if err := os.MkdirAll(filepath.Dir(path), 0700); err != nil {
		return err
	}
	out, err := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, mode)
	if err != nil {
		return err
	}
	_, copyErr := io.Copy(out, data)
	closeErr := out.Close()
	if copyErr != nil {
		return copyErr
	}
	return closeErr
}

func unpackZip(archive *zip.Reader, root string) error {
	for _, entry := range archive.File {
		name, err := archivePath(root, entry.Name)
		if err != nil {
			return err
		}
		if entry.FileInfo().IsDir() {
			if err := os.MkdirAll(name, 0700); err != nil {
				return err
			}
			continue
		}
		if !entry.Mode().IsRegular() {
			return fmt.Errorf("归档文件类型不受支持：%s", entry.Name)
		}
		reader, err := entry.Open()
		if err != nil {
			return err
		}
		err = writeFile(name, reader, 0600)
		reader.Close()
		if err != nil {
			return err
		}
	}
	return nil
}
