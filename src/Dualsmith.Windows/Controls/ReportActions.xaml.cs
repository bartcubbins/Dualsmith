// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;

namespace Dualsmith.Controls;

/// <summary>
/// Saves or copies the test report as a picture, including battery and stick history. The full report also contains the
/// controller's own counters.
/// </summary>
public sealed partial class ReportActions : UserControl
{
    private DeviceContext _ctx = null!;
    private Func<CheckRow[]> _rows = () => [];

    public ReportActions() => InitializeComponent();

    internal void Show(DeviceContext ctx, Func<CheckRow[]> rows)
    {
        _ctx = ctx;
        _rows = rows;
    }

    // Usage: counters for the full report.
    private async Task<byte[]> Picture(UsageStats? usage = null)
    {
        var d = _ctx.Device;
        var color = BodyColor.Find(_ctx.Profile.BodyColor)?.Name;
        string[] about =
        [
            d.IsEdge ? "DualSense Edge" : "DualSense", color == null ? "" : Loc.T(color),
            DateTime.Now.ToString("dd.MM.yyyy")
        ];
        var condition = new ConditionViewModel(_ctx.History, _ctx.Profile, () => _ctx.BatteryUse);
        condition.Update(d.State);

        var report = condition.Report(string.Join(" · ", about.Where(a => a != "")), _rows(), usage);
        var pad = PadStills.Find(AppServices.GetSkin(_ctx));
        return await Task.Run(() => ReportPicture.Draw(report, pad));
    }

    private void SavePicture(object sender, RoutedEventArgs e) =>
        Try(async () => await Save(await Picture(), ""));

    private void SaveFull(object sender, RoutedEventArgs e) => Try(async () =>
    {
        FullButton.IsEnabled = false;
        try
        {
            BoundText.SetText(Message, Loc.T("info.Reading"));
            var device = _ctx.Device;
            if (await Task.Run(() => UsageStats.From(device)) is not { } usage)
            {
                return Loc.T(device.IsBluetooth
                    ? "info.TheControllerDidNotAnswerThese"
                    : "info.TheControllerDidNotAnswer");
            }

            var saved = await Save(await Picture(usage), " full");
            return saved == "" || usage.IsFull ? saved : $"{saved}\n{Loc.T("info.ThisFirmwareGivesOnlyTheTotal")}";
        }
        finally
        {
            FullButton.IsEnabled = true;
        }
    });

    // mark: suffix of the file name, so that the full report does not overwrite the short one.
    // Returns message for the user.
    private static async Task<string> Save(byte[] picture, string mark)
    {
        var name = $"DualSense {DateTime.Now:yyyy-MM-dd}{mark}";
        if (await DataFile.PickPictureSavePath(name) is not { } path) return "";

        await File.WriteAllBytesAsync(path, picture);
        return Loc.F("health.Saved", path);
    }

    private void CopyPicture(object sender, RoutedEventArgs e) => Try(async () =>
    {
        var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(
            System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(await Picture()));
        var data = new DataPackage();
        data.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
        Clipboard.SetContent(data);
        // Keeps the data after the app has exited.
        Clipboard.Flush();

        return Loc.T("health.Copied");
    });

    private async void Try(Func<Task<string>> action)
    {
        try
        {
            BoundText.SetText(Message, await action());
        }
        catch (Exception ex)
        {
            BoundText.SetText(Message, Loc.F("health.ItDidNotWork", ex.Message));
        }
    }
}
