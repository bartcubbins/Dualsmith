// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI;
using Microsoft.Windows.Storage.Pickers;

namespace Dualsmith.Controls;

/// <summary>File dialogs. The result is null if the user cancelled.</summary>
public static class DataFile
{
    private static WindowId Owner => Win32Interop.GetWindowIdFromWindow(App.Window!.Handle);

    public static Task<string?> PickSavePath(string name) => PickSavePath(name, "calibration.CalibrationFile");

    public static Task<string?> PickSavePath(string name, string kind, string extension = ".json") =>
        PickSavePath(name, Loc.T(kind), extension, PickerLocationId.DocumentsLibrary);

    public static Task<string?> PickPictureSavePath(string name) =>
        PickSavePath(name, "PNG", ".png", PickerLocationId.PicturesLibrary);

    private static async Task<string?> PickSavePath(
        string name, string kind, string extension, PickerLocationId folder)
    {
        var picker = new FileSavePicker(Owner)
        {
            SuggestedFileName = name,
            DefaultFileExtension = extension,
            SuggestedStartLocation = folder
        };
        picker.FileTypeChoices.Add(kind, new List<string> { extension });
        return (await picker.PickSaveFileAsync())?.Path;
    }

    public static Task<string?> PickFileToOpen() => PickFile(PickerLocationId.DocumentsLibrary, ".json");

    /// <summary>Also accepts programs, to use their icon.</summary>
    public static Task<string?> PickPicture() =>
        PickFile(PickerLocationId.PicturesLibrary, ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".ico", ".exe");

    public static Task<string?> PickProgram() => PickFile(PickerLocationId.ComputerFolder, ".exe");

    private static async Task<string?> PickFile(PickerLocationId folder, params string[] extensions)
    {
        var picker = new FileOpenPicker(Owner) { SuggestedStartLocation = folder };
        foreach (var extension in extensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        return (await picker.PickSingleFileAsync())?.Path is { Length: > 0 } path ? path : null;
    }
}
