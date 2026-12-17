// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Text;
using Android.Text.Method;
using Android.Text.Style;
using Android.Views;
using Dualsmith.Core;

namespace Dualsmith.Droid;

/// <summary>Version, credits, trademarks and licences, like in the PC app.</summary>
internal static class AboutSheet
{
    // Defined in the project file.
    private const string Own = "licenses", Others = Own + "/third-party";

    /// <summary>Builds the last row of the settings.</summary>
    public static View Build() => Ui.Group(
        "settings.About",
        new Segment(
            Ui.Line(Logo(40), Names(Ui.Text("Dualsmith")), Ui.Icon(Resource.Drawable.ic_next, Ui.Muted)), Open));

    private static ImageView Logo(double size)
    {
        var logo = new ImageView(Ui.Context)
        {
            LayoutParameters = new ViewGroup.LayoutParams(Ui.Dp(size), Ui.Dp(size))
        };
        logo.SetImageResource(Resource.Mipmap.icon);
        return logo;
    }

    private static View Names(TextView name) =>
        Ui.Stack(2, name, Ui.Note(Loc.F("settings.AboutVersion", Updates.Current)));

    private static void Open() => Ui.Sheet(
        true,
        Ui.Line(Logo(64), Names(Ui.Heading("Dualsmith")), null),
        Ui.Text("settings.AboutText"),
        Ui.Note("settings.AboutLicense"),
        Ui.Note("settings.AboutThanks"),
        Ui.Caption("settings.Trademarks"),
        Ui.Note("settings.TrademarksText"),
        Ui.Note("settings.AboutNotSony"),
        Ui.Button("settings.OpenLicenses", OpenLicenses));

    private static void OpenLicenses()
    {
        var files = Ui.Context.Assets!.List(Others)!;
        var own = Licenses.OwnFrom(Read($"{Own}/ADDITIONAL-TERMS.txt"), Read($"{Own}/LICENSE.txt"));
        var others = Licenses.From(files.Where(f => f.EndsWith(".md")).Select(f => Read($"{Others}/{f}")));

        // Long notices referenced by the other licences.
        var notices = files.Where(f => f.EndsWith(".txt")).Select(f =>
            new Licenses.Section(f, [new Licenses.Part(true, [new Licenses.Run(Read($"{Others}/{f}"), null)])]));

        var rows = others.Prepend(own).Concat(notices).Select(section => new Segment(
            Ui.Line(null, Ui.Text(section.Title), Ui.Icon(Resource.Drawable.ic_next, Ui.Muted)),
            () => Open(section)));
        Ui.Sheet(true, Ui.Heading("settings.OpenLicenses"), new Segments([.. rows]));
    }

    private static string Read(string asset)
    {
        using var reader = new StreamReader(Ui.Context.Assets!.Open(asset));
        return reader.ReadToEnd();
    }

    private static void Open(Licenses.Section section) =>
        Ui.Sheet(true, [Ui.Heading(section.Title), .. section.Parts.Select(Paragraph)]);

    private static View Paragraph(Licenses.Part part)
    {
        if (part.IsLicense)
        {
            var license = Ui.Note(part.Runs[0].Text);
            license.Typeface = Ui.MonoFont;
            license.TextSize = 11;

            return license;
        }

        var words = new SpannableStringBuilder();
        foreach (var run in part.Runs)
        {
            var from = words.Length();
            words.Append(run.Text);

            if (run.Url != null)
            {
                words.SetSpan(new URLSpan(run.Url), from, words.Length(), SpanTypes.ExclusiveExclusive);
            }
        }

        var text = Ui.Text();
        text.TextFormatted = words;
        text.MovementMethod = LinkMovementMethod.Instance;
        text.SetLinkTextColor(Ui.Accent);

        return text;
    }
}
