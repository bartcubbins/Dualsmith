// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using WinRT;

namespace Dualsmith.Controls;

/// <summary>
/// Window background: Mica, acrylic or none. Does not use Window.SystemBackdrop, because WinUI crashes with a custom
/// class there when the theme changes ("The parameter is incorrect").
/// </summary>
internal sealed partial class WindowBackdrop
{
    private readonly FrameworkElement _content;
    private readonly SystemBackdropConfiguration _state = new() { IsInputActive = true };
    private ICompositionSupportsSystemBackdrop? _target;
    private ISystemBackdropControllerWithTargets? _controller;
    private float _clarity;

    /// <summary>Approximate page colour on top of it.</summary>
    public static Windows.UI.Color PageColor(bool isLight, bool isMica) => Ui.ToColor(
        isMica ? isLight ? 0xF3F3F3 : 0x202020
        : isLight ? 0xF9F9F9 : 0x2C2C2C);

    /// <param name="content">Determines the theme.</param>
    /// <param name="isAlwaysActive">Keep the effect while the window is inactive.</param>
    public WindowBackdrop(Window window, FrameworkElement content, bool isAlwaysActive = false)
        : this(content)
    {
        _target = window.As<ICompositionSupportsSystemBackdrop>();

        if (!isAlwaysActive)
        {
            // Solid colour while the window is inactive, like in other apps.
            window.Activated +=
                (_, e) => _state.IsInputActive = e.WindowActivationState != WindowActivationState.Deactivated;
        }

        window.Closed += (_, _) => Clear();
    }

    /// <summary>For XAML islands. Always active.</summary>
    public WindowBackdrop(DesktopWindowXamlSource source, FrameworkElement content)
        : this(content) => source.SystemBackdrop = new TargetFinder(SetTarget);

    private WindowBackdrop(FrameworkElement content)
    {
        _content = content;
        // Required by the backdrop controllers.
        content.DispatcherQueue.EnsureSystemDispatcherQueue();
        content.ActualThemeChanged += (_, _) => Paint();
    }

    // Only used to obtain the backdrop target, which WinUI passes to classes derived from SystemBackdrop.
    private sealed partial class TargetFinder(Action<ICompositionSupportsSystemBackdrop?> found) : SystemBackdrop
    {
        protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root) =>
            found(target);

        protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target) => found(null);
    }

    private void SetTarget(ICompositionSupportsSystemBackdrop? target)
    {
        _controller?.RemoveAllSystemBackdropTargets();
        _target = target;
        if (target != null)
        {
            _controller?.AddSystemBackdropTarget(target);
        }
    }

    public void ShowMica() => Show(MicaController.IsSupported() ? new MicaController() : null);

    /// <param name="clarity">Transparency, 0 to 1. The default acrylic is at about 0.85.</param>
    public void ShowAcrylic(double clarity)
    {
        _clarity = (float)Math.Clamp(clarity, 0, 1);
        if (_controller is DesktopAcrylicController)
        {
            // The slider is being moved.
            Paint();
        }
        else
        {
            Show(DesktopAcrylicController.IsSupported() ? new DesktopAcrylicController() : null);
        }
    }

    public void Clear() => Show(null);

    private void Show(ISystemBackdropControllerWithTargets? controller)
    {
        _controller?.RemoveAllSystemBackdropTargets();
        (_controller as IDisposable)?.Dispose();
        _controller = controller;
        if (controller == null) return;

        Paint();
        controller.SetSystemBackdropConfiguration(_state);
        if (_target != null)
        {
            controller.AddSystemBackdropTarget(_target);
        }
    }

    private void Paint()
    {
        var isLight = _content.ActualTheme == ElementTheme.Light;
        _state.Theme = isLight ? SystemBackdropTheme.Light : SystemBackdropTheme.Dark;

        if (_controller is not DesktopAcrylicController acrylic)
        {
            // Mica adapts to the theme automatically.
            return;
        }

        acrylic.TintColor = acrylic.FallbackColor = PageColor(isLight, isMica: false);
        acrylic.TintOpacity = 1 - _clarity;
        // Below this, bright backgrounds make text hard to read.
        acrylic.LuminosityOpacity = 1 - 0.2f * _clarity;
    }
}
