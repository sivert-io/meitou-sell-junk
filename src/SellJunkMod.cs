using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace SellJunk;

// Sell Junk: choose once what's junk, then sell all of it with one button in any shop
public sealed class SellJunkMod : IMod
{
    public void Initialize(ModContext context)
    {
        Look.Warm();
        context.RegisterCommand("selljunk.do", new JunkCodec());
        context.RegisterSnapshotExtra("selljunk.view", new SharedCodec<(JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour)>());
        context.AddSystem("selljunk", _ => new JunkClans(() => new JunkSystem(context.Folder)), SystemAnchor.End);
        context.AddFrame(frame => JunkSystem.Receive(frame.Snapshot));
        var known = new System.Collections.Concurrent.ConcurrentDictionary<string, Meitou.Simulation.Items.ItemInfo?>(StringComparer.Ordinal);
        JunkSystem.InfoOf = record => known.GetOrAdd(record, id => context.Data.Find(id) is { Type: not Meitou.Data.Fcs.FcsRecordType.VendorList } found ? Meitou.Simulation.Items.ItemInfo.From(found) : null);
        var window = new JunkWindow(context);
        window.Register();
        context.AddUi(window);
        context.AddFrame(window.Frame);
        context.AddKeyAction("open", "Open Sell Junk", _ => window.Toggle());
        window.MarkKey = context.AddKeyAction("mark", "Mark as junk or keep", _ => window.Mark(), Binding.Of(Key.J).With(KeyModifiers.Ctrl));
        ItemMarks.Hook(context, window.Flip);
    }
}

public enum Do : byte { Refresh, Sell, Junk, Keep, Weapons, Armour, Flip, Auto }

// Key: which thing, for Junk, Keep and Flip. Grade: the best grade that's still junk, for Weapons and Armour. -1 is none. For Auto, 1 is on
public sealed record JunkCommand(Do What, string Key = "", int Grade = -1) : SimCommand, IPausedCommand;

sealed class JunkCodec : ICommandCodec<JunkCommand>
{
    public void Write(BinaryWriter writer, JunkCommand command)
    {
        writer.Write((byte)command.What);
        writer.Write(command.Key);
        writer.Write(command.Grade);
    }

    public JunkCommand Read(BinaryReader reader, long tick)
    {
        var what = (Do)reader.ReadByte();
        if (what > Do.Auto) throw new InvalidDataException("Unknown sell junk command.");
        return new JunkCommand(what, reader.ReadString(), Math.Clamp(reader.ReadInt32(), -1, 5)) { Tick = tick };
    }
}

// One line in the window: all of the same thing in the same grade. Price is what this shop pays for the lot, 0 outside a shop
sealed record Line(string Key, string Name, int Count, bool Junk, long Price, string WhyNot);

// Shop: "" when nobody is trading. Things and Worth: what gets sold and for how much. Left: junk the shop has no money for. Far: everyone walked away from the shop
sealed record JunkView(IReadOnlyList<Line> Lines, int Weapons, int Armour, string Shop, long ShopMoney, int Things, long Worth, int Left = 0, bool Far = false, bool Auto = false)
{
    public static readonly JunkView Empty = new([], -1, -1, "", 0, 0, 0);
}
