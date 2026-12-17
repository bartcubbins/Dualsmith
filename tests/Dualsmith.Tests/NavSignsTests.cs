// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Xml.Linq;
using Dualsmith.Core;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class NavSignsTests
{
    private static readonly string App = Repository.At("src", "Dualsmith.Windows");

    private static string Read(string file) => File.ReadAllText(Repository.At("design", "menu-icons", file));

    [Fact]
    public void PagesHaveIconsInAllStyles()
    {
        // The upper menu items are created from the groups, the lower ones are defined in the window.
        var bottom = XDocument.Load(Path.Combine(App, "MainWindow.xaml"))
            .Descendants()
            .Where(e => e.Name.LocalName == "NavigationViewItem")
            .Select(e => e.Attribute("Tag")!.Value)
            .Append("settings");
        Assert.Equal([.. NavSigns.Groups.SelectMany(g => g), .. bottom], NavSigns.Pages);
        Assert.Equal(NavSigns.Pages.Length, NavSigns.Pages.Distinct().Count());

        foreach (var (look, _) in SettingsViewModel.NavLooks)
        {
            foreach (var page in NavSigns.Pages)
            {
                foreach (var isDark in new[] { false, true })
                {
                    Assert.Contains(
                        XDocument.Parse(NavSigns.Draw(look, page, false, isDark, "#0067c0", Read)).Descendants(),
                        e => e.Name.LocalName is "path" or "circle");
                }
            }
        }
    }

    [Fact]
    public void UnknownStyleFallsBackToLines()
    {
        foreach (var (look, _) in SettingsViewModel.NavLooks.Append(("something else", "")))
        {
            string Home(bool isChosen) => NavSigns.Draw(look, "home", isChosen, false, "#0067c0", Read);

            Assert.Equal(NavSigns.ShowsChoice(look), Home(true) != Home(false));
        }

        Assert.Equal(
            NavSigns.Draw(NavSigns.Lines, "sound", true, true, "#123456", Read),
            NavSigns.Draw("something else", "sound", true, true, "#123456", Read));
        Assert.Equal(NavSigns.Lines, new Core.Settings.AppSettings().NavLook);
    }
}
