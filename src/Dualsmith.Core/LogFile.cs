// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

/// <summary>Log file with a size limit. When it is full, the older half is removed.</summary>
/// <param name="between">Separator between entries. The file is only truncated at a separator.</param>
internal sealed class LogFile(string name, int mostBytes, string between)
{
    public void Append(string folder, string text)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        text = ReadTail(text, mostBytes / 2);

        if (File.Exists(file) && new FileInfo(file).Length + text.Length > mostBytes)
        {
            File.WriteAllText(file, ReadTail(File.ReadAllText(file), mostBytes / 2));
        }

        File.AppendAllText(file, text);
    }

    /// <summary>As many complete entries from the end as fit.</summary>
    public string ReadTail(string text, int letters)
    {
        if (text.Length <= letters) return text;

        var from = text.IndexOf(between, text.Length - letters, StringComparison.Ordinal);
        return from < 0 || from + between.Length == text.Length
            ? text[^letters..]
            : text[(from + between.Length)..];
    }
}
