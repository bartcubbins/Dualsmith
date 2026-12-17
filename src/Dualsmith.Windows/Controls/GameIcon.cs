// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Dualsmith.Controls;

/// <summary>Icon of a profile: the one chosen by the user, otherwise the icon of the game or a default.</summary>
public sealed partial class GameIcon : UserControl
{
    public IReadOnlyList<string> Programs { get; set; } = [];

    /// <summary>See <see cref="Core.Settings.GameProfile.Icon"/>.</summary>
    public string Chosen { get; set; } = "";

    public double Size { get; set; } = 40;

    public GameIcon()
    {
        IsTabStop = false;
        VerticalAlignment = VerticalAlignment.Center;
        Loading += (_, _) =>
        {
            if (Content == null)
            {
                LoadIcon();
            }
        };
    }

    private async void LoadIcon()
    {
        var sign = GamesViewModel.GetSign(Chosen);
        var tile = new Border
        {
            Width = Size,
            Height = Size,
            CornerRadius = new CornerRadius(Size / 5),
            Style = Ui.Style("IconTileStyle"),
            Child = Ui.Icon(sign ?? "\uE7FC", Size * 0.45)
        };
        Content = tile;
        if (sign != null) return;

        if (Chosen != "" && GetPath(Chosen) is var own && File.Exists(own))
        {
            Show(own);
            return;
        }

        foreach (var program in Programs)
        {
            if (await Task.Run(() => Find(program)) is not { } file) continue;

            Show(file);
            return;
        }

        void Show(string file) =>
            tile.Child = new Image { Source = new BitmapImage(new Uri(file)), Margin = new Thickness(Size / 10) };
    }

    // Icons are cached, because a profile only stores the name of the program, not its path.
    private static string GetFile(string program) => GetPath(Path.GetFileName(program).ToLowerInvariant() + ".png");

    private static string GetPath(string file) =>
        Path.Combine(AppServices.Icons, Path.GetFileName(file));

    private const string Own = Core.Settings.ProfileFile.OwnPicture;

    /// <summary>Uses a picture or the icon of a program for a profile.</summary>
    /// <returns>Value for the profile, null if the file cannot be used.</returns>
    public static async Task<string?> ImportIcon(string path)
    {
        var name = $"{Own}{Guid.NewGuid():N}.png";
        return await SaveIcon(path, GetPath(name)) ? name : null;
    }

    /// <summary>Deletes a picture created by <see cref="ImportIcon"/>.</summary>
    public static void Delete(string icon)
    {
        if (!icon.StartsWith(Own, StringComparison.Ordinal)) return;

        try
        {
            File.Delete(GetPath(icon));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still in use somewhere. Leaves a few kilobytes in the folder.
        }
    }

    private static async Task<string?> Find(string program)
    {
        var kept = GetFile(program);
        if (File.Exists(kept)) return kept;

        var open = AppPlatform.Current.Programs.Open().FirstOrDefault(p => p.Program.Equals(
            program, StringComparison.OrdinalIgnoreCase));
        return open.File is { Length: > 0 } && await SaveIcon(open.File) ? kept : null;
    }

    /// <summary>Caches the icon of a program.</summary>
    /// <param name="path">Full path of the program.</param>
    public static Task<bool> SaveIcon(string path) => SaveIcon(path, GetFile(path));

    private static async Task<bool> SaveIcon(string path, string kept)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
            // Write to a temporary file first, so that a partial file is never cached.
            var aside = $"{kept}.{Guid.NewGuid():N}";
            if (!await FilePicture.Save(path, aside)) return false;

            File.Move(aside, kept, true);
            return true;
        }
        catch (Exception ex)
        {
            // Store apps and protected programs cannot be read: keep the default icon.
            Debug.WriteLine($"Icon of {path}: {ex.Message}");
            return false;
        }
    }
}
