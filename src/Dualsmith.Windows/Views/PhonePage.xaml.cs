// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Pairing and settings of the Android app.</summary>
public sealed partial class PhonePage : UserControl
{
    private RemoteViewModel Vm { get; }

    private static string App => Homepage.PhoneApp.AbsoluteUri;

    public PhonePage() : this(AppServices.Remote, AppServices.Settings.Settings.Remote) { }

    internal PhonePage(IRemoteServer server, RemoteSettings settings)
    {
        Vm = new RemoteViewModel(
            server, settings, AppServices.Settings.Save, work => DispatcherQueue.Post(() => work()));
        InitializeComponent();
        Ui.RunEvery(this, 1000, Vm.Show);
        Unloaded += (_, _) => Vm.Dispose();
    }

    private static Visibility HasPhones(KnownPhone[] phones) => VisibleIf.Not(phones.Length == 0);

    private static Visibility HasNoPhones(KnownPhone[] phones) => VisibleIf.Not(phones.Length > 0);

    public static string GetState(bool isConnected) => Loc.T(isConnected ? "remote.Connected" : "remote.NotConnected");

    private void Forget(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is KnownPhone phone)
        {
            Vm.Forget(phone);
        }
    }
}
