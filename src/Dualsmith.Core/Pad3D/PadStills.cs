// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;

namespace Dualsmith.Pad3D;

/// <summary>
/// Cache of static controller pictures. Some skins are included, others are rendered on demand. Until then the closest
/// available one is used.
/// </summary>
public static class PadStills
{
    // Increment when the model or the shader changes, so that the pictures are rendered again.
    private const int Look = 3;
    // The number of cached colours that are not in use. About half a megabyte each.
    private const int MaxUnused = 6;

    /// <summary>Skins with pictures that ship with the app.</summary>
    public static readonly string[] Shipped = ["white", "black", "red", "blue", "anniversary"];

    // Picture name -> file.
    private static readonly Dictionary<string, string> Known = [];
    // Skin id -> name of its last picture.
    private static readonly Dictionary<string, string> LastOf = [];
    // Names, most recently used last.
    private static readonly List<string> Used = [];
    private static string? _folder;

    /// <summary>Skins the user can choose from. Their pictures are never deleted.</summary>
    public static Func<IEnumerable<PadSkin>> Saved { get; set; } = () => PadSkin.All;

    /// <summary>Renders the pictures of a skin and calls <see cref="Request"/>. Null if not supported.</summary>
    public static Action<PadSkin>? Painter { get; set; }

    /// <summary>A new picture is available. May be raised on a background thread.</summary>
    public static event Action? Changed;

    /// <summary>Path of the shadow behind a picture, the same for all skins.</summary>
    public static string Shadow { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "Pad", "shadow.png");

    /// <summary>Identical for skins that look the same.</summary>
    public static string GetName(PadSkin s) => Shipped.Contains(s.Id)
        ? s.Id
        : $"{Look}-{s.Shell:X6}{s.Second:X6}{s.Center:X6}{s.Keys:X6}{s.Ink:X6}{s.Sticks:X6}"
            + $"{(int)s.Finish}{(s.IsRetro ? 1 : 0)}";

    /// <summary>Path of the best picture available right now.</summary>
    /// <param name="isNotice">The small square version without glow, for notifications.</param>
    public static string Find(PadSkin skin, bool isNotice = false)
    {
        var name = GetName(skin);
        if (name == skin.Id) return Ready(name, isNotice);

        lock (Known)
        {
            if (!Known.ContainsKey(name))
            {
                var file = Path.Combine(Folder(), name + ".png");
                if (File.Exists(file))
                {
                    Known[name] = file;
                    // Marks it as used, see Forget.
                    File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
                }
            }

            if (Known.TryGetValue(name, out var found))
            {
                MarkUsed(skin, name);
                return isNotice ? GetNotice(found) : found;
            }
        }

        Painter?.Invoke(skin);
        lock (Known)
        {
            // While the colours are being edited, the previous picture is the closest match.
            return LastOf.TryGetValue(skin.Id, out var before) && Known.TryGetValue(before, out var last)
                ? isNotice ? GetNotice(last) : last
                : Ready(ClosestTo(skin), isNotice);
        }
    }

    private static void MarkUsed(PadSkin skin, string name)
    {
        LastOf[skin.Id] = name;
        if (Used.Count > 0 && Used[^1] == name) return;

        Used.Remove(name);
        Used.Add(name);
    }

    /// <summary>Built-in skin that looks most similar.</summary>
    public static string ClosestTo(PadSkin skin)
    {
        if (Shipped.Contains(skin.Id)) return skin.Id;
        if (skin.IsRetro) return "anniversary";

        var color = PadSkin.Rgb(skin.Shell);
        if (skin.HasSecond)
        {
            color = (color + PadSkin.Rgb(skin.Second)) / 2;
        }

        return PadSkin.All
            .Where(s => Shipped.Contains(s.Id) && !s.IsRetro)
            .MinBy(s => (PadSkin.Rgb(s.Shell) - color).LengthSquared())!.Id;
    }

    /// <summary>Target paths for the painter. The second one is for notifications.</summary>
    public static (string Picture, string Notice) FilesFor(PadSkin skin)
    {
        var file = Path.Combine(Folder(), GetName(skin) + ".png");
        return (file, GetNotice(file));
    }

    /// <summary>Both files have been written.</summary>
    public static void Request(PadSkin skin)
    {
        lock (Known)
        {
            var name = GetName(skin);
            Known[name] = FilesFor(skin).Picture;
            MarkUsed(skin, name);

            foreach (var gone in DeleteUnused(Folder(), Saved(), Used, MaxUnused))
            {
                Known.Remove(gone);
            }
        }

        Changed?.Invoke();
    }

    private static string Ready(string id, bool isNotice) =>
        Path.Combine(AppContext.BaseDirectory, "Assets", "Pad", (isNotice ? "notice-" : "") + id + ".png");

    private static string GetNotice(string file) =>
        Path.Combine(Path.GetDirectoryName(file)!, "notice-" + Path.GetFileName(file));

    private static string Folder()
    {
        if (_folder != null) return _folder;

        var folder = Path.Combine(SettingsStore.UsualFolder, "Pictures of colors");
        Directory.CreateDirectory(folder);
        DeleteUnused(folder, Saved(), [], MaxUnused);

        return _folder = folder;
    }

    /// <summary>
    /// Deletes old pictures. Every colour that is tried out creates some, so only the most recently used ones are kept.
    /// </summary>
    /// <param name="saved">Skins whose pictures must be kept.</param>
    /// <param name="used">Picture names, most recently used last. Pictures that are not listed are older.</param>
    /// <returns>Names of the deleted pictures.</returns>
    internal static string[] DeleteUnused(string folder, IEnumerable<PadSkin> saved, List<string> used, int max)
    {
        var needed = saved.Select(GetName).ToHashSet();
        var gone = new List<string>();
        var kept = 0;

        foreach (var file in new DirectoryInfo(folder).GetFiles("*.png")
            .Where(f => !f.Name.StartsWith("notice-", StringComparison.Ordinal))
            .OrderByDescending(f => used.IndexOf(Path.GetFileNameWithoutExtension(f.Name)))
            .ThenByDescending(f => f.LastWriteTimeUtc))
        {
            var name = Path.GetFileNameWithoutExtension(file.Name);
            if (needed.Contains(name) || file.Name.StartsWith($"{Look}-", StringComparison.Ordinal) && kept++ < max)
            {
                continue;
            }

            try
            {
                file.Delete();
                File.Delete(GetNotice(file.FullName));
                gone.Add(name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Retry next time.
            }
        }

        return [.. gone];
    }
}
