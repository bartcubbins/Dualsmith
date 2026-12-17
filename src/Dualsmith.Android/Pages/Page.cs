// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;

namespace Dualsmith.Droid;

/// <summary>A tab or a part of it. Recreated for every controller and every visit.</summary>
internal abstract class Page(RemoteClient client)
{
    protected RemoteClient Client { get; } = client;

    /// <summary>Local copy of the PC settings.</summary>
    protected DeviceProfile Profile { get; } = client.Profile;

    /// <summary>Additional data this page needs from the PC.</summary>
    protected virtual RemoteTopic Topic => RemoteTopic.None;

    /// <summary>The page shows live input. Otherwise the PC sends the state less often.</summary>
    protected virtual bool IsLive => true;

    public void Open()
    {
        Client.SetWatching(IsLive);
        Client.Follow(Topic);
    }

    public abstract View Build();

    /// <summary>The settings were changed on the PC.</summary>
    public virtual void Refresh() { }

    /// <summary>State, profiles or topic data have changed.</summary>
    public virtual void StateChanged() { }

    /// <summary>Called for every frame.</summary>
    public virtual void Frame(InputState s) { }

    public virtual void Close() => Client.Follow(RemoteTopic.None);

    protected Action Edited(params string[] groups) => () =>
    {
        foreach (var g in groups)
        {
            Client.Edit(g);
        }
    };
}
