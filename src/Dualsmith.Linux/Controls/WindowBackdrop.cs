// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Platform;
using Dualsmith.Shell;
using SkiaSharp;
using Uno.UI.NativeElementHosting;
using Uno.UI.Xaml;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;
using Windows.UI;
using Rectangle = System.Drawing.Rectangle;

namespace Dualsmith.Controls;

/// <summary>
/// Window background, like in the Windows app. Acrylic uses the blur of the desktop, which KWin supports. Mica is
/// approximated from the wallpaper. Otherwise the window has a solid colour.
/// </summary>
internal sealed class WindowBackdrop
{
    // The maximum transparency of acrylic. Windows also normalises the brightness of the backdrop, which is not
    // possible here, so more than this would make text hard to read on bright backgrounds.
    private const double Max = 0.4;

    private readonly IntPtr _window;
    private readonly Panel _content;
    private readonly MicaView _mica = new();
    private double _clarity;
    private bool _isMica, _isBlurred;
    private System.Drawing.Size _blurred;
    // Average.
    private Color? _micaColor;

    // The wallpaper used for the current Mica. The file name is empty if there is none.
    private (string File, DateTime Changed, bool IsLight)? _source;

    /// <summary>Approximate page colour on top of it.</summary>
    public static Color PageColor(bool isLight, bool isMica) => Ui.ToColor(
        isMica ? isLight ? 0xF3F3F3 : 0x202020
        : isLight ? 0xF9F9F9 : 0x2C2C2C);

    /// <summary>Tint on top of the blurred background.</summary>
    /// <param name="clarity">Transparency, 0 to 1.</param>
    public static SolidColorBrush Acrylic(bool isLight, double clarity) =>
        new(PageColor(isLight, isMica: false) with { A = (byte)(255 * (1 - Max * clarity)) });

    /// <param name="content">Determines the theme.</param>
    public WindowBackdrop(Window window, Panel content)
    {
        _window = GetHandle(window);
        _content = content;
        ApplyClear(window, content);

        Grid.SetRowSpan(_mica, 3);
        content.Children.Insert(0, _mica);
        content.ActualThemeChanged += (_, _) => Paint();
        window.AppWindow.Changed += (_, _) =>
        {
            PlaceMica();
            if (_isBlurred)
            {
                Blur();
            }
        };
        var queue = content.DispatcherQueue;
        FrontWindow.Changed += () => queue.Post(Paint);
    }

    public static IntPtr GetHandle(Window window) => ((X11NativeWindow)window.GetNativeWindow()!).WindowId;

    /// <summary>Removes the opaque background that Uno draws by default.</summary>
    public static void ApplyClear(Window window, FrameworkElement content)
    {
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        window.SetBackground(clear);
        content.Loaded += (_, _) =>
        {
            for (var at = VisualTreeHelper.GetParent(content); at != null; at = VisualTreeHelper.GetParent(at))
            {
                if (at is Panel panel)
                {
                    panel.Background = clear;
                }
            }
        };
    }

    public void ShowMica() => Show(true, 0);

    /// <param name="clarity">Transparency, 0 to 1.</param>
    public void ShowAcrylic(double clarity) => Show(false, Math.Clamp(clarity, 0, 1));

    public void Clear() => Show(false, 0);

    private void Show(bool isMica, double clarity)
    {
        (_isMica, _clarity) = (isMica, clarity);
        Paint();
    }

    private void Paint()
    {
        var isLight = _content.ActualTheme == ElementTheme.Light;
        // Solid colour while the window is inactive, like on Windows.
        var isActive = FrontWindow.Is(_window);
        var clarity = isActive && X11.CanBlur ? _clarity : 0;
        _content.Background = _isMica || AppServices.Settings.Settings.SimpleMode
            ? new SolidColorBrush(PageColor(isLight, isMica: true))
            : Acrylic(isLight, clarity);
        _isBlurred = clarity > 0;
        _blurred = default;
        Blur();

        _mica.Visibility = _isMica && isActive ? Visibility.Visible : Visibility.Collapsed;
        ColorTitle(isLight);
        if (_isMica && isActive)
        {
            _ = FollowWallpaper(isLight);
        }
    }

    // Must be repeated after every resize.
    private void Blur()
    {
        var size = _isBlurred ? X11.GetPlace(_window).Size : default;
        if (_isBlurred && size == _blurred) return;

        _blurred = size;
        X11.Blur(_window, _isBlurred ? [new Rectangle(0, 0, size.Width, size.Height)] : []);
    }

    // The title bar is opaque, so it gets the closest solid colour.
    private void ColorTitle(bool isLight)
    {
        var plain = PageColor(isLight, _isMica || AppServices.Settings.Settings.SimpleMode);
        var active = _isMica && _source?.IsLight == isLight ? _micaColor ?? plain : plain;
        TitleColors.Show(_window, ToDrawing(active), ToDrawing(plain), isLight);

        static System.Drawing.Color ToDrawing(Color c) => System.Drawing.Color.FromArgb(c.R, c.G, c.B);
    }

    // Checks for a new wallpaper whenever the window is activated.
    private async Task FollowWallpaper(bool isLight)
    {
        try
        {
            PlaceMica();
            var screen = _mica.Screen;
            if (screen.Height == 0) return;

            var number = X11.Monitors.FindIndex(m => m.All == screen);
            var file = await Task.Run(
                () => Wallpaper.Find(number, (double)screen.Width / screen.Height, !isLight)) ?? "";
            var source = (file, File.GetLastWriteTimeUtc(file.Length > 0 ? file : "/"), isLight);
            if (source == _source) return;

            _source = source;
            var picture = file.Length > 0 ? await Task.Run(() => MicaPicture.Create(file, !isLight)) : null;
            // Not replaced in the meantime.
            if (source == _source)
            {
                _micaColor = picture == null ? null : GetAverage(picture);
                _mica.Show(picture);
                ColorTitle(isLight);
            }
        }
        catch (Exception ex)
        {
            // Falls back to the solid colour.
            ErrorLog.Once("Mica", ex);
        }
    }

    private static Color GetAverage(SKImage picture)
    {
        using var whole = SKBitmap.FromImage(picture);
        using var one = whole.Resize(
            new SKImageInfo(1, 1, SKColorType.Rgba8888),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var color = one.GetPixel(0, 0);
        return Color.FromArgb(255, color.Red, color.Green, color.Blue);
    }

    private void PlaceMica()
    {
        if (_isMica)
        {
            _mica.Place(X11.GetPlace(_window));
        }
    }

    // The wallpaper stays fixed to the screen while the window moves.
    private sealed partial class MicaView : SKCanvasElement
    {
        private SKImage? _picture;
        private Rectangle _window;

        /// <summary>Monitor of the window, in pixels.</summary>
        public Rectangle Screen { get; private set; }

        public MicaView() => IsHitTestVisible = false;

        public void Show(SKImage? picture)
        {
            _picture?.Dispose();
            _picture = picture;
            Invalidate();
        }

        public void Place(Rectangle window)
        {
            if (window == _window) return;

            _window = window;
            Screen = X11.GetMonitor(window).All;
            Invalidate();
        }

        protected override void RenderOverride(SKCanvas canvas, Size area)
        {
            if (_picture == null || _window.Width == 0) return;

            var scale = (float)area.Width / _window.Width;
            var all = SKRect.Create(
                (Screen.X - _window.X) * scale, (Screen.Y - _window.Y) * scale, Screen.Width * scale,
                Screen.Height * scale);
            canvas.DrawImage(_picture, all, new SKSamplingOptions(SKFilterMode.Linear));
        }
    }
}
