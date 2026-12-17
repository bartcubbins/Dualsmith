// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text.Json;

namespace Dualsmith.Core;

/// <summary>
/// Interface languages. The code holds only keys like "settings.Language", the texts are in the Locales folder, one
/// file per language.
/// A new file there is a new language: "@language" in it is the name shown in the settings.
/// An unknown key is returned as is, so it is safe to pass values that are not translatable.
/// "settings.Language@linux" takes the place of "settings.Language" in the Linux app.
/// </summary>
public static class Loc
{
    /// <summary>Suffix of keys that only apply to Linux.</summary>
    public const string ForLinux = "@linux";

    private const string Prefix = "Locales.", Suffix = ".json", NameKey = "@language", Fallback = "en";

    public static readonly string[] Codes = [.. typeof(Loc).Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(Suffix, StringComparison.Ordinal))
        .Select(n => n[Prefix.Length..^Suffix.Length]).Order()];

    public static (string Code, string Name)[] Languages => [.. Codes.Select(c => (c, Load(c)[NameKey]))];

    private static Dictionary<string, string> _texts = [];

    /// <summary>Current language code.</summary>
    public static string Now { get; private set; } = Fallback;

    /// <param name="code">Language code, or "auto" for the system language.</param>
    public static void Set(string code)
    {
        if (code == "auto")
        {
            code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        }

        Now = Codes.Contains(code) ? code : Fallback;
        _texts = Load(Now);
    }

    public static Stream Open(string code) => typeof(Loc).Assembly.GetManifestResourceStream(Prefix + code + Suffix)!;

    private static Dictionary<string, string> Load(string code)
    {
        using var file = Open(code);
        var texts = JsonSerializer.Deserialize(file, AppJson.Default.DictionaryStringString)!;
        return Choose(texts, OperatingSystem.IsLinux()).ToDictionary(t => t.Key, t => UseNonBreakingSpaces(t.Value));
    }

    /// <summary>
    /// French uses a space before some punctuation, German and Spanish before "%". The language files have regular
    /// spaces, which are replaced with non-breaking ones here.
    /// </summary>
    public static string UseNonBreakingSpaces(string text)
    {
        foreach (var sign in ":;?!%")
        {
            text = text.Replace($" {sign}", $"\u00A0{sign}");
        }

        return text;
    }

    /// <summary>Picks the texts for the current platform.</summary>
    public static Dictionary<string, string> Choose(Dictionary<string, string> texts, bool isLinux)
    {
        foreach (var key in texts.Keys.Where(k => k.EndsWith(ForLinux, StringComparison.Ordinal)).ToList())
        {
            if (isLinux)
            {
                texts[key[..^ForLinux.Length]] = texts[key];
            }

            texts.Remove(key);
        }

        return texts;
    }

    public static string T(string key) => _texts.GetValueOrDefault(key, key);

    /// <summary>Capitalises a status text.</summary>
    public static string State(string key) =>
        T(key) is { Length: > 0 } text ? char.ToUpperInvariant(text[0]) + text[1..] : "";

    /// <summary>Same with {0} placeholders.</summary>
    public static string F(string key, params object[] args) => string.Format(T(key), args);

    /// <summary>Label in front of a value, for example "Sound: ". French has a space before the colon.</summary>
    public static string TitleWithColon(string key) => T(key) + (Now == "fr" ? "\u00A0: " : ": ");
}
