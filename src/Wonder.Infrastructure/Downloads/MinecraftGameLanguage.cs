// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Wonder.Infrastructure;

internal static class MinecraftGameLanguage
{
    internal static string Select(JsonElement assets, string gameVersion, CultureInfo culture)
    {
        if (culture.Equals(CultureInfo.InvariantCulture)) culture = CultureInfo.InstalledUICulture;
        var languages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (assets.ValueKind == JsonValueKind.Object)
            foreach (var item in assets.EnumerateObject())
            {
                var path = item.Name;
                var slash = path.LastIndexOf('/');
                if (slash < 0 || path[..slash] is not ("minecraft/lang" or "lang") || Path.GetExtension(path) is not (".json" or ".lang")) continue;
                var code = Path.GetFileNameWithoutExtension(path);
                languages.TryAdd(code, code);
            }

        // Language file names in the actual release preserve its spelling, including snapshots.
        var neutral = culture.TwoLetterISOLanguageName;
        var region = culture.Name.Split('-').Skip(1).FirstOrDefault(part => part.Length == 2 && part.All(char.IsAsciiLetter));
        var exact = region is null ? neutral : neutral + "_" + region;
        if (languages.TryGetValue(exact, out var match)) return match;
        var preferred = neutral == "zh"
            ? culture.Name.Contains("Hant", StringComparison.OrdinalIgnoreCase) || culture.Name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase) ||
                culture.Name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase) || culture.Name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase)
                ? "zh_TW" : "zh_CN"
            : SpecificLanguage(neutral);
        if (languages.TryGetValue(preferred, out match)) return match;
        var sameLanguage = languages.Values.Order(StringComparer.Ordinal).FirstOrDefault(code => code.StartsWith(neutral + "_", StringComparison.OrdinalIgnoreCase));
        if (sameLanguage is not null && neutral != "en") return sameLanguage;
        var legacy = languages.Count > 0 ? languages.Values.Any(code => code.Any(char.IsAsciiLetterUpper))
            : Version.TryParse(gameVersion, out var release) && release.Major == 1 && release.Minor < 11;
        var fallback = languages.Count == 0 && !string.IsNullOrEmpty(exact) && exact.Contains('_') ? exact
            : languages.Count == 0 && preferred.Contains('_') ? preferred : "en_US";
        return legacy ? fallback : fallback.ToLowerInvariant();
    }

    private static string SpecificLanguage(string neutral)
    {
        try { return CultureInfo.CreateSpecificCulture(neutral).Name.Replace('-', '_'); }
        catch (CultureNotFoundException) { return neutral; }
    }

    internal static void InitializeNewInstance(string path, string? language)
    {
        if (string.IsNullOrEmpty(language)) return;
        if (!File.Exists(path) || !File.ReadLines(path).Any(HasLanguage))
        {
            PublishWithSharedOptions(path, language, () => { });
            return;
        }
        // This file belongs to a new pack in its staging directory. Its defaults are not player settings.
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var reader = new StreamReader(path, new UTF8Encoding(false), true))
            {
                reader.Peek();
                using var writer = new StreamWriter(temporary, false, reader.CurrentEncoding);
                while (reader.ReadLine() is { } line)
                    writer.WriteLine(line.StartsWith("lang:", StringComparison.Ordinal) ? "lang:" + language : line);
            }
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }

    internal static void PublishWithSharedOptions(string path, string? language, Action publish)
    {
        if (string.IsNullOrEmpty(language)) { publish(); return; }
        bool existed = File.Exists(path);
        if (existed && File.ReadLines(path).Any(HasLanguage)) { publish(); return; }
        FileStream? file = null;
        long originalLength = -1;
        try
        {
            file = new FileStream(path, existed ? FileMode.Open : FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
            originalLength = file.Length;
            // Recheck under the writer lock in case another shared instance initialized the file.
            using var reader = new StreamReader(file, Encoding.UTF8, true, leaveOpen: true);
            while (reader.ReadLine() is { } line)
                if (HasLanguage(line)) { publish(); return; }
            var encoding = reader.CurrentEncoding;
            var needsNewline = false;
            if (file.Length > 0)
            {
                var ending = new byte[Math.Min(file.Length, encoding.GetByteCount("\n"))];
                file.Position = file.Length - ending.Length;
                file.ReadExactly(ending);
                needsNewline = !ending.AsSpan().SequenceEqual(encoding.GetBytes("\n")) && !ending.AsSpan().SequenceEqual(encoding.GetBytes("\r"));
            }
            file.Seek(0, SeekOrigin.End);
            file.Write(encoding.GetBytes((needsNewline ? Environment.NewLine : "") + "lang:" + language + Environment.NewLine));
            file.Flush();
            publish();
        }
        catch
        {
            if (file is not null && originalLength >= 0)
            {
                file.SetLength(originalLength);
                if (!existed) { file.Dispose(); File.Delete(path); }
            }
            throw;
        }
        finally { file?.Dispose(); }
    }

    private static bool HasLanguage(string line) => line.StartsWith("lang:", StringComparison.Ordinal) && line[5..].Trim().Length > 0;
}
