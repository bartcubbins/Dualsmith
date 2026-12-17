// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Authentication;
using Android.Content.PM;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Dualsmith.Core;
using Dualsmith.Core.Remote;
using Google.Android.Material.ProgressIndicator;
using Google.Android.Material.TextField;

namespace Dualsmith.Droid;

/// <summary>Shown while there is no connection to a PC.</summary>
internal static class ConnectPage
{
    public static View Build(PcLink link) => link.State switch
    {
        LinkState.NeedsPermission => Message(
            "android.NetworkAccess",
            Loc.T("android.WhyNetworkAccess"),
            Ui.Button("android.Allow", link.RequestPermission, true)),
        LinkState.Searching => Search(link),
        // A new code would not help, so do not offer one.
        LinkState.Refused when link.Refusal is { Error: RemoteError.OtherVersion } refusal =>
            VersionMismatch(link, refusal),
        LinkState.Refused => Message(
            link.Refusal?.Error == RemoteError.UnknownPhone ? "android.ThePcForgotThisPhone" : "android.AnotherKey",
            Loc.T(link.Refusal?.Error == RemoteError.UnknownPhone
                ? "android.ConnectWithANewCode"
                : "android.WhyAnotherKey"),
            Ui.Button("android.TryAgain", link.Start),
            Ui.Button("android.ConnectAnew", link.Forget, true)),
        LinkState.Lost => Message(
            Loc.F("android.NoConnection", Name),
            Loc.T(Store.Settings.Pc is { } pc && RemoteSearch.IsElsewhere(pc.Address)
                ? "android.OtherNetwork"
                : "android.WhyNoConnection"),
            OtherPcButton(link)),
        _ => Message(Loc.F("android.ConnectingTo", Name), ""),
    };

    private static string Name => Store.Settings.Pc?.Name ?? Loc.T("android.Pc");

    // The PC did not respond. A common reason is that the phone is on the guest network.
    private static string ExplainNoAnswer(params string[] addresses) =>
        RemoteSearch.IsElsewhere(addresses) ? "android.OtherNetwork" : "android.CouldNotConnect";

    // The protocol versions differ, so tell the user which app is outdated.
    private static string GetUpdateHint(RemoteRefused refusal) =>
        refusal.IsPcOlder ? "android.UpdateThePc" : "android.UpdateThePhone";

    private static View VersionMismatch(PcLink link, RemoteRefused refusal)
    {
        var message = Message(
            "android.AnotherVersion",
            Loc.T(GetUpdateHint(refusal)),
            Ui.Button("android.TryAgain", link.Start, true),
            OtherPcButton(link));

        return !refusal.IsPcOlder && PhoneUpdates.Build() is { } updates ? Ui.Groups(message, updates) : message;
    }

    private static View OtherPcButton(PcLink link) =>
        Ui.Button(
            "android.AnotherPc",
            () => Ui.Confirm(
                "android.AnotherPc", Loc.F("android.ForgetThePc", Name), "android.ConnectAnew", link.Forget));

    /// <summary>Text below the 3D model.</summary>
    public static View Message(string title, string text, params View[] actions)
    {
        var heading = Ui.Heading(title);
        var note = Ui.Note(text);
        heading.Gravity = note.Gravity = GravityFlags.CenterHorizontal;
        note.Visible(text != "");

        var all = Ui.Stack([heading, note, .. actions]);
        // Next to the model in landscape.
        all.SetGravity(GravityFlags.CenterVertical);
        all.SetPadding(Ui.Dp(8), Ui.Dp(8), Ui.Dp(8), Ui.Dp(24));

        return all;
    }

    private static LinearProgressIndicator Busy() =>
        new(Ui.Context) { Indeterminate = true, TrackCornerRadius = Ui.Dp(2) };

    // One step on the PC and one button here. Everything else is further down.
    private static View Search(PcLink link)
    {
        var camera = Ui.Context.PackageManager!.HasSystemFeature(PackageManager.FeatureCameraAny);
        var rows = new List<Segment>();

        foreach (var (pc, address) in link.Found)
        {
            rows.Add(Ui.Row(
                Resource.Drawable.ic_games,
                pc.Name,
                out var where,
                Resource.Drawable.ic_next,
                () => PromptCode(link, pc.Name, (address, pc.Port))));
            where.Text = address;
        }

        if (link.Found.Count == 0)
        {
            rows.Add(Ui.NoteSegment("android.NothingFoundYet"));
        }

        rows.Add(Ui.Row(
            Resource.Drawable.ic_keyboard,
            "android.TypeTheAddress",
            out var hint,
            Resource.Drawable.ic_next,
            () => PromptCode(link, "android.TypeTheAddress", null)));
        hint.Text = Loc.T("android.WhereTheAddressIs");

        var scan = Ui.Button("android.Scan", () => Scan(link), true, Resource.Drawable.ic_scan);
        scan.Visible(camera);
        var badge = Ui.Badge();
        var mark = new FrameLayout(Ui.Context);
        mark.AddView(badge, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.CenterHorizontal));

        return Ui.Stack(
            0,
            mark,
            Message("android.LetsFindThePc", Loc.T("android.HowToBegin"), scan),
            Ui.Group(camera ? "android.WithoutTheCamera" : "android.PcsInTheNetwork", [.. rows]));
    }

    private static (TextInputLayout Box, TextInputEditText Text) Field(string hint)
    {
        var (box, text) = Ui.Field(hint);
        // The code consists of Latin letters and digits, regardless of the keyboard language.
        text.InputType = InputTypes.ClassText | InputTypes.TextFlagCapCharacters
            | InputTypes.TextFlagNoSuggestions | InputTypes.TextVariationVisiblePassword;
        text.Typeface = Ui.MonoFont;
        // The library uses two types for the same flags.
        text.ImeOptions = (ImeAction)((int)ImeFlags.ForceAscii | (int)ImeFlags.NoExtractUi);

        return (box, text);
    }

    private const string Camera = Android.Manifest.Permission.Camera;
    public const int CameraRequest = 2;

    /// <summary>Requests camera permission first if necessary. The activity continues with the result.</summary>
    public static void Scan(PcLink link)
    {
        if (Ui.Context.CheckSelfPermission(Camera) != Permission.Granted)
        {
            Ui.Context.RequestPermissions([Camera], CameraRequest);
            return;
        }

        var stage = new FrameLayout(Ui.Context) { ClipToOutline = true };
        var round = new Android.Graphics.Drawables.GradientDrawable();
        round.SetColor(Ui.Inset);
        round.SetCornerRadius(Ui.Dp(28));
        stage.Background = round;

        var eye = new Scanner(Ui.Context);
        stage.AddView(eye);
        var note = Ui.Note("android.PointTheCamera");
        var busy = Busy();
        busy.Visible(false);

        Google.Android.Material.Button.MaterialButton again = null!;
        again = Ui.Button("android.TryAgain", () =>
        {
            again.Visible(false);
            note.Show(Loc.T("android.PointTheCamera"));
            eye.On = true;
        }, true);
        again.Visible(false);
        var sheet = Ui.Sheet(true, Ui.Heading("android.Scan"), stage, note, busy, again);
        stage.LayoutParameters!.Height = Ui.Dp(Math.Min(
            300, Ui.Context.Resources!.Configuration!.ScreenHeightDp * 0.5));

        void Stopped(string why)
        {
            eye.On = false;
            note.Show(Loc.T(why));
            again.Visible(true);
        }

        eye.Failed += () => Stopped("android.NoCamera");
        eye.Found += async text =>
        {
            if (!eye.On) return;

            if (PairingQr.Read(text) is not { } pc)
            {
                note.Show(Loc.T("android.NotOurCode"));
                return;
            }

            eye.On = false;
            note.Show(Loc.T("android.Connecting"));
            busy.Visible(true);

            if (await Pair(link, pc) is { } problem)
            {
                Stopped(problem);
            }
            else
            {
                sheet.Dismiss();
            }

            busy.Visible(false);
        };
    }

    // Returns an error message, or null on success.
    private static async Task<string?> Pair(PcLink link, (string[] Addresses, int Port, string Code) pc)
    {
        try
        {
            await link.Pair(pc.Addresses, pc.Port, pc.Code);
            return null;
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Dualsmith", ex.ToString());
            return ex switch
            {
                RemoteRefused { Error: RemoteError.OtherVersion } refusal => GetUpdateHint(refusal),
                RemoteRefused => "android.OldCode",
                AuthenticationException => "android.CouldNotEncrypt",
                _ => ExplainNoAnswer(pc.Addresses),
            };
        }
    }

    /// <summary>Handles the pairing link opened by the camera app.</summary>
    public static void OpenLink(PcLink link, string text)
    {
        if (PairingQr.Read(text) is not { } pc) return;

        // Any web page can open this link, so ask before replacing the paired PC.
        if (Store.Settings.Pc is { } known && link.State != LinkState.Refused)
        {
            Ui.Confirm("android.AnotherPc", Loc.F("android.LeaveThePc", known.Name), "android.Connect", Connect);
        }
        else
        {
            Connect();
        }

        async void Connect()
        {
            var note = Ui.Note("android.Connecting");
            var busy = Busy();
            var sheet = Ui.Sheet(true, Ui.Heading("android.ConnectToThePc"), note, busy);
            var problem = await Pair(link, pc);
            busy.Visible(false);

            if (problem == null)
            {
                sheet.Dismiss();
            }
            else
            {
                note.Show(Loc.T(problem));
            }
        }
    }

    // To: null if the user also has to enter the address.
    private static void PromptCode(PcLink link, string title, (string Address, int Port)? to)
    {
        var (addressBox, address) = Field("android.Address");
        address.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextVariationUri;
        addressBox.HelperText = Loc.T("android.WhereTheAddressIs");
        addressBox.Visible(to == null);
        var (codeBox, code) = Field("android.Code");
        codeBox.HelperText = Loc.T("android.WhereTheCodeIs");

        var busy = Busy();
        busy.Visible(false);
        Google.Android.Material.Button.MaterialButton connect = null!;
        Google.Android.Material.BottomSheet.BottomSheetDialog sheet = null!;
        connect = Ui.Button("android.Connect", async () =>
        {
            addressBox.Error = null;
            codeBox.Error = null;

            var where = to ?? PcLink.ReadAddress(address.Text ?? "");
            if (where == null)
            {
                addressBox.Error = Loc.T("android.NotAnAddress");
                return;
            }

            if (PairingCode.Read(code.Text ?? "") is not { } typed)
            {
                codeBox.Error = Loc.T("android.NotACode");
                return;
            }

            connect.Enabled = false;
            busy.Visible(true);

            try
            {
                await link.Pair([where.Value.Address], where.Value.Port, typed);
                sheet.Dismiss();
            }
            catch (RemoteRefused ex)
            {
                codeBox.Error = Loc.T(ex.Error == RemoteError.OtherVersion
                    ? GetUpdateHint(ex)
                    : "android.WrongCode");
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("Dualsmith", ex.ToString());
                (to == null ? addressBox : codeBox).Error = Loc.T(ex is AuthenticationException
                    ? "android.CouldNotEncrypt"
                    : ExplainNoAnswer(where.Value.Address));
            }

            connect.Enabled = true;
            busy.Visible(false);
        }, true);
        sheet = Ui.Sheet(true, Ui.Heading(title), addressBox, codeBox, busy, connect);
        sheet.Window!.SetSoftInputMode(SoftInput.AdjustResize | SoftInput.StateVisible);
        (to == null ? address : code).RequestFocus();
    }
}
