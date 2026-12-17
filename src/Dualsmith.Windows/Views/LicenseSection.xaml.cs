// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace Dualsmith.Views;

/// <summary>A third-party component with links and its licence.</summary>
public sealed partial class LicenseSection : UserControl
{
    public LicenseSection(Licenses.Section section)
    {
        InitializeComponent();
        Heading.Text = section.Title;
        var license = (DataTemplate)Resources["License"];

        foreach (var part in section.Parts)
        {
            Parts.Children.Add(part.IsLicense ? Repeater.CreateElement(license, part.Runs[0].Text) : Paragraph(part));
        }
    }

    private static TextBlock Paragraph(Licenses.Part part)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        foreach (var run in part.Runs)
        {
            var words = new Run { Text = run.Text };
            if (run.Url == null)
            {
                text.Inlines.Add(words);
            }
            else
            {
                text.Inlines.Add(new Hyperlink { NavigateUri = new Uri(run.Url), Inlines = { words } });
            }
        }

        return text;
    }
}
