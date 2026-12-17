// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.ViewModels;

/// <param name="Page">Tag of the page.</param>
/// <param name="Profile">Id of the edited profile, null for the active one.</param>
public readonly record struct PageStop(string Page, string? Profile = null);

/// <summary>Navigation history, including the edited profile.</summary>
public sealed class PageHistory
{
    private const int Max = 50;

    private readonly List<PageStop> _before = [];
    // Navigation started by the app instead of the menu.
    private PageStop? _next;
    private bool _goesBack;

    public PageStop Now { get; private set; } = new("home");
    public bool CanGoBack => _before.Count > 0;

    /// <summary>Pages whose settings belong to a profile.</summary>
    public static bool SetsUpProfile(string page) => page is "calibration" or "lighting" or "trackpad" or "emulation";

    /// <summary>The app is about to navigate to this page.</summary>
    public void SetNext(PageStop next) => _next = next;

    /// <summary>The page was opened. Remembers the previous one.</summary>
    public void Visit(string page)
    {
        // Keep the edited profile while navigating between its pages.
        var to = _next is { } next && next.Page == page
            ? next
            : new PageStop(page, SetsUpProfile(page) && Now.Page != "games" ? Now.Profile : null);
        _next = null;

        if (!_goesBack && to != Now)
        {
            // Select the edited profile when returning to the list.
            _before.Add(Now.Page == "games" && to.Profile != null ? Now with { Profile = to.Profile } : Now);
            if (_before.Count > Max)
            {
                _before.RemoveAt(0);
            }
        }

        _goesBack = false;
        Now = to;
    }

    /// <summary>Previous page, null if there is none.</summary>
    public PageStop? StepBack()
    {
        if (!CanGoBack) return null;

        var to = _before[^1];
        _before.RemoveAt(_before.Count - 1);
        _next = to;
        _goesBack = true;

        return to;
    }

    /// <summary>Another profile was selected on the same page.</summary>
    public void Choose(string? profile) => Now = Now with { Profile = profile };
}
