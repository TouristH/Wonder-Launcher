// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Text;
using Avalonia.Input;
using Wonder.Application;
using Wonder.Infrastructure;

namespace Wonder.Desktop;

internal static class YggdrasilServerDrop
{
    private const string ImportPrefix = "authlib-injector:yggdrasil-server:";
    private const int MaxPayloadLength = 8192;
    private static readonly DataFormat<byte[]> UriList = DataFormat.CreateBytesPlatformFormat("text/uri-list");
    private static readonly DataFormat<byte[]> WindowsUrl = DataFormat.CreateBytesPlatformFormat("UniformResourceLocatorW");
    private static readonly DataFormat<byte[]> MacUrl = DataFormat.CreateBytesPlatformFormat("public.url");

    public static string? GetAddress(IDataTransfer data, bool allowPlainAddress = false)
    {
        var text = data.TryGetText();
        var import = ParseAddress(text, allowPlainAddress: false);
        if (import is not null) return import;

        var uri = ReadUriList(Decode(data.TryGetValue(UriList), Encoding.UTF8))
            ?? Decode(data.TryGetValue(WindowsUrl), Encoding.Unicode)
            ?? Decode(data.TryGetValue(MacUrl), Encoding.UTF8);
        return ParseAddress(uri, allowPlainAddress) ?? ParseAddress(text, allowPlainAddress);
    }

    private static string? ParseAddress(string? value, bool allowPlainAddress)
    {
        if (value is null || value.Length > MaxPayloadLength) return null;
        var address = value.Trim();
        if (address.StartsWith(ImportPrefix, StringComparison.OrdinalIgnoreCase))
            address = Uri.UnescapeDataString(address[ImportPrefix.Length..]);
        else if (!allowPlainAddress)
            return null;

        if (!address.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || address.Any(char.IsWhiteSpace)) return null;
        try { return YggdrasilAuthenticator.NormalizeServerUrl(address); }
        catch (AccountAuthenticationException) { return null; }
    }

    private static string? Decode(byte[]? data, Encoding encoding)
        => data is not null && data.Length <= MaxPayloadLength * sizeof(char) ? encoding.GetString(data).TrimEnd('\0') : null;

    private static string? ReadUriList(string? list)
    {
        if (list is null || list.Length > MaxPayloadLength) return null;
        using var lines = new StringReader(list);
        string? address = null;
        while (lines.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            if (address is not null) return null;
            address = line;
        }
        return address;
    }
}
