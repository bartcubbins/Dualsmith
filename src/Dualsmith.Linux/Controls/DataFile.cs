// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Windows.Storage.Pickers;

namespace Dualsmith.Controls;

/// <summary>File dialogs. The result is null if the user cancelled.</summary>
public static class DataFile
{
    public static Task<string?> PickSavePath(string name) => PickSavePath(name, "calibration.CalibrationFile");

    public static Task<string?> PickSavePath(string name, string kind, string extension = ".json") =>
        PickSavePath(name, Loc.T(kind), extension, PickerLocationId.DocumentsLibrary);

    public static Task<string?> PickPictureSavePath(string name) =>
        PickSavePath(name, "PNG", ".png", PickerLocationId.PicturesLibrary);

    private static async Task<string?> PickSavePath(
        string name, string kind, string extension, PickerLocationId folder)
    {
        var picker = new FileSavePicker
        {
            // Linux dialogs do not append it.
            SuggestedFileName = name + extension,
            SuggestedStartLocation = folder
        };
        picker.FileTypeChoices.Add(kind, new List<string> { extension });
        return (await picker.PickSaveFileAsync())?.Path;
    }

    public static Task<string?> PickFileToOpen() => PickFile(PickerLocationId.DocumentsLibrary, ".json");

    public static Task<string?> PickPicture() =>
        PickFile(PickerLocationId.PicturesLibrary, ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".ico");

    /// <summary>Accepts any file, since Linux programs have no extension.</summary>
    public static Task<string?> PickProgram() => PickFile(PickerLocationId.ComputerFolder, "*");

    private static async Task<string?> PickFile(PickerLocationId folder, params string[] extensions)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = folder };
        foreach (var extension in extensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        return (await picker.PickSingleFileAsync())?.Path is { Length: > 0 } path ? path : null;
    }
}
