// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Tmds.DBus.Protocol;

namespace Dualsmith.Tray;

/// <summary>
/// Menu of the tray icon (com.canonical.dbusmenu), which is drawn by the desktop. Items are identified by number, 0 is
/// the root.
/// </summary>
/// <param name="post">Runs an action on the main thread, because D-Bus calls arrive on others.</param>
internal sealed class TrayMenuItems(Action<Action> post, Func<List<TrayMenuItem?>> make) : IPathMethodHandler
{
    public const string Folder = "/MenuBar";

    private static readonly ReadOnlyMemory<byte> Description = """
        <interface name="com.canonical.dbusmenu">
          <property name="Version" type="u" access="read"/>
          <property name="TextDirection" type="s" access="read"/>
          <property name="Status" type="s" access="read"/>
          <property name="IconThemePath" type="as" access="read"/>
          <method name="GetLayout">
            <arg type="i" direction="in"/><arg type="i" direction="in"/><arg type="as" direction="in"/>
            <arg type="u" direction="out"/><arg type="(ia{sv}av)" direction="out"/>
          </method>
          <method name="GetGroupProperties">
            <arg type="ai" direction="in"/><arg type="as" direction="in"/><arg type="a(ia{sv})" direction="out"/>
          </method>
          <method name="GetProperty">
            <arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="out"/>
          </method>
          <method name="Event">
            <arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="in"/>
            <arg type="u" direction="in"/>
          </method>
          <method name="EventGroup"><arg type="a(isvu)" direction="in"/><arg type="ai" direction="out"/></method>
          <method name="AboutToShow"><arg type="i" direction="in"/><arg type="b" direction="out"/></method>
          <method name="AboutToShowGroup">
            <arg type="ai" direction="in"/><arg type="ai" direction="out"/><arg type="ai" direction="out"/>
          </method>
          <signal name="LayoutUpdated"><arg type="u"/><arg type="i"/></signal>
          <signal name="ItemsPropertiesUpdated"><arg type="a(ia{sv})"/><arg type="a(ias)"/></signal>
        </interface>
        """u8.ToArray();

    private List<TrayMenuItem?> _items = [];
    private uint _version;

    public string Path => Folder;
    public bool HandlesChildPaths => false;

    public async ValueTask HandleMethodAsync(MethodContext context)
    {
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([Description]);
            return;
        }

        if (context.IsPropertiesInterfaceRequest)
        {
            DBusProperties.Answer(context, new()
            {
                ["Version"] = 3u,
                ["TextDirection"] = "ltr",
                ["Status"] = "normal",
                ["IconThemePath"] = new Array<string>()
            });
            return;
        }

        switch (context.Request.MemberAsString)
        {
            case "AboutToShow":
                // Forces the panel to reload the items.
                Reply(context, true);
                break;
            case "GetLayout":
                await Refresh();
                Reply(context, _items);
                break;
            case "GetGroupProperties":
                ReplyWithLooks(context);
                break;
            case "GetProperty":
                ReplyWithOne(context);
                break;
            case "Event":
                var (id, what) = ReadEvent(context.Request);
                DBusProperties.ReplyEmpty(context);
                OnEvent(id, what);
                break;
            case "EventGroup":
                foreach (var (item, name) in ReadEvents(context.Request))
                {
                    OnEvent(item, name);
                }

                ReplyWithNothing(context, 1);
                break;
            case "AboutToShowGroup":
                ReplyWithNothing(context, 2);
                break;
            default:
                context.ReplyUnknownMethodError();
                break;
        }
    }

    private async Task Refresh()
    {
        var made = new TaskCompletionSource<List<TrayMenuItem?>>();
        post(() => made.SetResult(make()));
        _items = await made.Task;
        _version++;
    }

    private void OnEvent(int id, string what)
    {
        if (what == "clicked" && GetItem(id) is { } item)
        {
            post(item.Run);
        }
    }

    private TrayMenuItem? GetItem(int id) => id > 0 && id <= _items.Count ? _items[id - 1] : null;

    private static (int Id, string What) ReadEvent(Message message)
    {
        var reader = message.GetBodyReader();
        return (reader.ReadInt32(), reader.ReadString());
    }

    private static List<(int Id, string What)> ReadEvents(Message message)
    {
        List<(int, string)> events = [];
        var reader = message.GetBodyReader();
        var end = reader.ReadArrayStart(DBusType.Struct);
        while (reader.HasNext(end))
        {
            reader.AlignStruct();
            events.Add((reader.ReadInt32(), reader.ReadString()));
            reader.ReadVariantValue();
            // Timestamp.
            reader.ReadUInt32();
        }

        return events;
    }

    private Dictionary<string, VariantValue> GetLook(int id)
    {
        if (id == 0) return new() { ["children-display"] = "submenu" };
        if (GetItem(id) is not { } item) return new() { ["type"] = "separator" };

        // A single underscore marks an access key.
        var look = new Dictionary<string, VariantValue> { ["label"] = item.Text.Replace("_", "__") };
        if (item.IsOn is { } isOn)
        {
            look["toggle-type"] = "checkmark";
            look["toggle-state"] = isOn ? 1 : 0;
        }

        return look;
    }

    private static void Reply(MethodContext context, bool answer)
    {
        using var writer = context.CreateReplyWriter("b");
        writer.WriteBool(answer);
        context.Reply(writer.CreateMessage());
    }

    private void Reply(MethodContext context, List<TrayMenuItem?> items)
    {
        using var writer = context.CreateReplyWriter("u(ia{sv}av)");
        writer.WriteUInt32(_version);
        writer.WriteStructureStart();
        writer.WriteInt32(0);
        writer.WriteDictionary(GetLook(0));

        var children = writer.WriteArrayStart(DBusType.Variant);
        for (var id = 1; id <= items.Count; id++)
        {
            writer.WriteVariant(Struct.Create(
                id, new Dict<string, VariantValue>(GetLook(id)), new Array<VariantValue>()));
        }

        writer.WriteArrayEnd(children);
        context.Reply(writer.CreateMessage());
    }

    private void ReplyWithLooks(MethodContext context)
    {
        var asked = context.Request.GetBodyReader().ReadArrayOfInt32();
        using var writer = context.CreateReplyWriter("a(ia{sv})");
        var all = writer.WriteArrayStart(DBusType.Struct);

        // An empty list means all properties.
        foreach (var id in asked.Length > 0 ? asked : [.. Enumerable.Range(0, _items.Count + 1)])
        {
            writer.WriteStructureStart();
            writer.WriteInt32(id);
            writer.WriteDictionary(GetLook(id));
        }

        writer.WriteArrayEnd(all);
        context.Reply(writer.CreateMessage());
    }

    private void ReplyWithOne(MethodContext context)
    {
        var question = context.Request.GetBodyReader();
        if (!GetLook(question.ReadInt32()).TryGetValue(question.ReadString(), out var value))
        {
            context.ReplyError("org.freedesktop.DBus.Error.InvalidArgs", "No such property");
            return;
        }

        using var writer = context.CreateReplyWriter("v");
        writer.WriteVariant(value);
        context.Reply(writer.CreateMessage());
    }

    // Returns an empty list: there were no unknown items.
    private static void ReplyWithNothing(MethodContext context, int lists)
    {
        using var writer = context.CreateReplyWriter(string.Concat(Enumerable.Repeat("ai", lists)));
        for (var i = 0; i < lists; i++)
        {
            writer.WriteArray(Array.Empty<int>());
        }

        context.Reply(writer.CreateMessage());
    }
}
