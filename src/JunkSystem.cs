using System.Text;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Localisation;
using Meitou.Simulation.Trading;

namespace SellJunk;

// Knows what's junk and sells it through the game's own trade, so prices, the shop's money and undoing a sale work as always
sealed class JunkSystem(string folder) : ITickSystem, IModSaveData, IWorldReady, IPausedCommandHandler
{
    const long ShowEveryMs = 500;

    internal static volatile bool Wanted;
    internal static volatile JunkView Published = JunkView.Empty;

    // What you decided about single things: true is junk, false is keep. It counts for more than the rules
    readonly Dictionary<string, bool> _marks = [];
    int _weapons, _armour;      // 0 is the worst grade: rusted weapons and prototype armour
    long _next;

    public void Ready(World world, bool fromSave)
    {
        if (!fromSave)
        {
            _marks.Clear();
            (_weapons, _armour) = (0, 0);
        }
        Published = JunkView.Empty;
        _next = 0;
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        bool ours = false;
        foreach (var command in commands)
        {
            if (command is not JunkCommand junk) continue;
            ours = true;
            switch (junk.What)
            {
                case Do.Sell: Sell(world); break;
                case Do.Junk: _marks[junk.Key] = true; break;
                case Do.Keep: _marks[junk.Key] = false; break;
                case Do.Weapons: _weapons = junk.Grade; break;
                case Do.Armour: _armour = junk.Grade; break;
            }
        }
        if (ours) Publish(world);
    }

    public void SlowWorld(World world)
    {
        Test(world);
        if (Wanted && Environment.TickCount64 >= _next) Publish(world);
    }

    // ---- What's junk

    static int GradeOf(ItemInstance item) => ShopQuality.HasQuality(item.Type) ? ShopQuality.GradeOf(item.Type, item.GearLevel) : -1;

    static string KeyOf(ItemInstance item) => item.Record + "|" + GradeOf(item);

    bool Junk(ItemInstance item)
    {
        if (_marks.TryGetValue(KeyOf(item), out bool junk)) return junk;
        int grade = GradeOf(item);
        if (grade < 0 || item.Unique) return false;
        return item.Type switch
        {
            FcsRecordType.Weapon or FcsRecordType.Crossbow => grade <= _weapons,
            FcsRecordType.Armour => grade <= _armour,
            _ => false,
        };
    }

    // In a bag and free to go. What people wear or hold in their hands is never for sale, and neither is a bag with something in it
    static bool Loose(ItemInstance item) => item.Section is "main" or "backpack_content" && !item.LockedOn && !item.IsLocked && item.Contents is not { Items.Count: > 0 };

    // ---- The shop

    sealed record Counter(TradeSystem Trade, TradeWindow Window, int Customer, int Trader, Shop Shop, Squad Squad, Market Market);

    static Counter? Open(World world)
    {
        if (world.SystemOf<TradeSystem>() is not { } trade) return null;
        foreach (var window in trade._windows)
            if (window.Open && window.Seat.Faction.Index == world.Player.Faction && trade.Resolve(world, window, out int c, out int t, out var shop) && shop is not null
                && world.Squads.Find(world.Characters.Cold(t)!.SquadId) is { } squad)
                return new Counter(trade, window, c, t, shop, squad, trade.Market(world));
        return null;
    }

    // A thief who tries it gets caught, so what you stole or what's forbidden here stays in the bag
    static string WhyNot(World world, Counter at, ItemInstance item, int faction)
    {
        var terms = at.Shop.Terms;
        if (!terms.BuysStolen && item.IsStolenFor(faction, at.Trade._data)) return "stolen";
        return !terms.BuysIllegal && at.Trade.IsIllegal(world, at.Market, terms, item.Record) ? "forbidden here" : "";
    }

    static IEnumerable<int> Sellers(World world, Counter? at)
    {
        // The game leaves the trade open when the customer wanders off, but they can't sell anything from there
        if (at is not null) return at.Trade.Sellers(world, at.Window, at.Customer, at.Trader).Where(s => TradeSystem.InReach(world, s, at.Trader, at.Trade.Settings.PassRange)).ToList();
        var people = new List<int>();
        var table = world.Characters;
        for (int slot = 0; slot < table.HighWater; slot++)
            if (table.Cold(slot) is { IsPlayer: true, DiedTick: < 0, Inventory: not null } cold && cold.Faction == world.Player.Faction) people.Add(slot);
        return people;
    }

    static long Money(World world, Counter at) => at.Trade.ShopMoney(world, at.Squad, at.Shop, TradeSystem.PurseOf(world, at.Window, world.Characters.Cold(at.Customer)));

    static long Price(World world, Counter at, ItemInstance item, int faction) => at.Trade.Price(world, at.Window, at.Market, item, item.Quantity, true, at.Shop.Terms, faction);

    void Sell(World world)
    {
        if (Open(world) is not { } at) return;
        int faction = world.Player.Faction;
        // The dearest first, so the shop's money goes to what's worth the most
        var junk = Sellers(world, at).SelectMany(s => world.Characters.Cold(s)!.Inventory!.All().Where(i => Loose(i) && Junk(i) && WhyNot(world, at, i, faction) == "").Select(i => (Seller: s, Item: i)))
            .OrderByDescending(j => Price(world, at, j.Item, faction) / Math.Max(1, j.Item.Quantity)).ToList();
        if (junk.Count == 0)
        {
            world.PostAll(Sellers(world, at).Any() ? "You have no junk this shop takes." : "Nobody is close enough to the shop.");
            return;
        }
        int wanted = junk.Sum(j => j.Item.Quantity), sold = 0;
        long before = Money(world, at);
        foreach (var (seller, item) in junk)
        {
            var cold = world.Characters.Cold(seller)!;
            if (at.Trade.Affordable(world, at.Window, at.Market, item, item.Quantity, true, at.Shop.Terms, cold.Faction, Money(world, at)) == 0) continue;
            int Has() => cold.Inventory!.All().Where(i => i.Record == item.Record).Sum(i => i.Quantity);
            int had = Has();
            var items = cold.Inventory!.All().ToList();
            var token = new InventoryItemToken(items.IndexOf(item), item.Record, item.Section, item.X, item.Y, item.Quantity, item.Quality) { ModTag = item.ModTag, Tags = item.Tags };
            // The trade belongs to one customer at a time, so it goes to whoever has the item
            var who = world.Characters.IdOf(seller);
            if (at.Trade.CustomerTrades(world, at.Window, who)) at.Trade.Sell(world, at.Window, new SellItem(token, item.Quantity) { From = who, Tick = world.Tick });
            sold += had - Has();
            if (!at.Window.Open) break;
        }
        if (at.Window.Open) at.Trade.CustomerTrades(world, at.Window, world.Characters.IdOf(at.Customer));
        long earned = before - Money(world, at);
        string left = sold < wanted ? $" The shop ran out of money, {wanted - sold} left." : "";
        world.PostAll(sold == 0 ? "The shop can't afford any of your junk." : $"Sold {(sold == 1 ? "1 thing" : $"{sold} things")} for c.{earned:N0}.{left}");
    }

    // ---- Showing it

    void Publish(World world)
    {
        _next = Environment.TickCount64 + ShowEveryMs;
        var at = Open(world);
        int faction = world.Player.Faction;
        var lines = new Dictionary<string, Line>();
        int things = 0;
        long worth = 0;
        foreach (int seller in Sellers(world, at))
            foreach (var item in world.Characters.Cold(seller)!.Inventory!.All())
            {
                if (!Loose(item)) continue;
                string key = KeyOf(item), why = at is null ? "" : WhyNot(world, at, item, faction);
                bool junk = Junk(item);
                long price = at is null || why != "" ? 0 : Price(world, at, item, faction);
                if (junk && at is not null && why == "") (things, worth) = (things + item.Quantity, worth + price);
                lines[key] = lines.TryGetValue(key, out var line)
                    ? line with { Count = line.Count + item.Quantity, Price = line.Price + price, WhyNot = why == "" ? line.WhyNot : why }
                    : new Line(key, ShopQuality.LabelWithGrade(item).Trim(), item.Quantity, junk, price, why);
            }
        string shop = at is null ? "" : world.ShownName(world.Characters.Cold(at.Trader)!, ShownPlace.Window);
        bool far = at is not null && !Sellers(world, at).Any();
        Published = new JunkView([.. lines.Values.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)], _weapons, _armour, shop, at is null ? 0 : Money(world, at), things, worth, far);
    }

    // ---- Saving

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(1);
        w.Write(_weapons);
        w.Write(_armour);
        w.Write(_marks.Count);
        foreach (var (key, junk) in _marks.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            w.Write(key);
            w.Write(junk);
        }
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        _marks.Clear();
        (_weapons, _armour) = (0, 0);
        if (r.ReadInt32() != 1) return;
        (_weapons, _armour) = (r.ReadInt32(), r.ReadInt32());
        for (int i = r.ReadInt32(); i > 0; i--) _marks[r.ReadString()] = r.ReadBoolean();
    }

    // For testing without the window: MEITOU_JUNK_TEST=1 writes the list to test.txt
    static readonly bool Testing = Environment.GetEnvironmentVariable("MEITOU_JUNK_TEST") is { Length: > 0 };

    void Test(World world)
    {
        if (!Testing || world.Tick % 600 != 0) return;
        Publish(world);
        File.AppendAllText(Path.Combine(folder, "test.txt"), $"tick {world.Tick} shop '{Published.Shop}' {Published.ShopMoney}: {Published.Things} worth {Published.Worth}\n"
            + string.Join("", Published.Lines.Select(l => $"  {l.Name} x{l.Count} {(l.Junk ? "JUNK" : "keep")} {l.Price} {l.WhyNot}\n")));
    }
}
