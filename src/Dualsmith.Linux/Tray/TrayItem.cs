// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Tmds.DBus.Protocol;

namespace Dualsmith.Tray;

/// <summary>StatusNotifierItem service: icon, tooltip and clicks.</summary>
/// <param name="clicked">Receives the screen position, 0 if unknown.</param>
internal sealed class TrayItem(DBusConnection bus, IntPtr window, Action<int, int> clicked) : IPathMethodHandler
{
    private const string Interface = "org.kde.StatusNotifierItem";

    private static readonly ReadOnlyMemory<byte> Description = """
        <interface name="org.kde.StatusNotifierItem">
          <property name="Category" type="s" access="read"/>
          <property name="Id" type="s" access="read"/>
          <property name="Title" type="s" access="read"/>
          <property name="Status" type="s" access="read"/>
          <property name="WindowId" type="i" access="read"/>
          <property name="IconName" type="s" access="read"/>
          <property name="IconPixmap" type="a(iiay)" access="read"/>
          <property name="ToolTip" type="(sa(iiay)ss)" access="read"/>
          <property name="ItemIsMenu" type="b" access="read"/>
          <property name="Menu" type="o" access="read"/>
          <method name="Activate"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
          <method name="SecondaryActivate"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
          <method name="ContextMenu"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
          <method name="Scroll"><arg type="i" direction="in"/><arg type="s" direction="in"/></method>
          <signal name="NewIcon"/>
          <signal name="NewToolTip"/>
        </interface>
        """u8.ToArray();

    private Array<Struct<int, int, Array<byte>>> _picture = [];
    // No change signals before the first query.
    private volatile bool _isWatched;

    public string Path => "/StatusNotifierItem";
    public bool HandlesChildPaths => false;

    /// <summary>Tooltip, the first line is the title.</summary>
    public string Tip
    {
        get;
        set
        {
            if (value == field) return;

            field = value;
            EmitSignal("NewToolTip");
        }
    } = "Dualsmith";

    /// <param name="pixels">ARGB, 4 bytes per pixel.</param>
    public void SetPicture(int width, int height, byte[] pixels)
    {
        _picture = [Struct.Create(width, height, new Array<byte>(pixels))];
        EmitSignal("NewIcon");
    }

    // The panel then reads the property again.
    private void EmitSignal(string signal)
    {
        if (!_isWatched) return;

        using var writer = bus.GetMessageWriter();
        writer.WriteSignalHeader(path: Path, @interface: Interface, member: signal);
        bus.TrySendMessage(writer.CreateMessage());
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        _isWatched = true;
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([Description]);
        }
        else if (context.IsPropertiesInterfaceRequest)
        {
            DBusProperties.Answer(context, Properties());
        }
        else if (context.Request.MemberAsString is "Activate" or "SecondaryActivate")
        {
            var place = context.Request.GetBodyReader();
            var (x, y) = (place.ReadInt32(), place.ReadInt32());
            DBusProperties.ReplyEmpty(context);
            clicked(x, y);
        }
        else
        {
            // The panel opens the menu itself.
            context.ReplyUnknownMethodError();
        }

        return default;
    }

    private Dictionary<string, VariantValue> Properties()
    {
        var lines = Tip.Split('\n', 2);
        return new()
        {
            ["Category"] = "Hardware",
            ["Id"] = "dualsmith",
            ["Title"] = "Dualsmith",
            ["Status"] = "Active",
            ["WindowId"] = (int)window,
            ["IconName"] = "",
            ["IconPixmap"] = _picture,
            ["ToolTip"] = Struct.Create(
                "", new Array<Struct<int, int, Array<byte>>>(), lines[0], lines.Length > 1 ? lines[1] : ""),
            ["ItemIsMenu"] = false,
            ["Menu"] = new ObjectPath(TrayMenuItems.Folder)
        };
    }
}

/// <summary>The standard org.freedesktop.DBus.Properties interface.</summary>
internal static class DBusProperties
{
    public static void Answer(MethodContext context, Dictionary<string, VariantValue> all)
    {
        var question = context.Request.GetBodyReader();
        // Interface name, there is only one.
        question.ReadString();

        switch (context.Request.MemberAsString)
        {
            case "GetAll":
            {
                using var writer = context.CreateReplyWriter("a{sv}");
                writer.WriteDictionary(all);
                context.Reply(writer.CreateMessage());
                break;
            }
            case "Get" when all.TryGetValue(question.ReadString(), out var value):
            {
                using var writer = context.CreateReplyWriter("v");
                writer.WriteVariant(value);
                context.Reply(writer.CreateMessage());
                break;
            }
            default: context.ReplyUnknownMethodError(); break;
        }
    }

    public static void ReplyEmpty(MethodContext context)
    {
        using var writer = context.CreateReplyWriter(null);
        context.Reply(writer.CreateMessage());
    }
}
