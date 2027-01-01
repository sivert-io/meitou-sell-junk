using System.Text;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Localisation;
using Meitou.Simulation.Trading;

namespace SellJunk;

// One simulation side for each clan
sealed class JunkClans(Func<JunkSystem> make) : PerClan<(JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour)>(make), IModSaveData, IPausedCommandHandler
{
    protected override object Send(List<(int Clan, (JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour) View)> all) => Coop<(JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour)>.Send(all);
}

// Knows what's junk and sells it through the game's own trade, so prices, the shop's money and undoing a sale work as always
sealed class JunkSystem(string folder) : IModSaveData, IClanBrain<(JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour)>
{
    const long ShowEveryMs = 500;

    internal static volatile bool Wanted;
    internal static volatile JunkView Published = JunkView.Empty;

    // What you decided about single things: true is junk, false is keep. It counts for more than the rules
    readonly Dictionary<string, bool> _marks = [];
    int _weapons, _armour;      // 0 is the worst grade: rusted weapons and prototype armour
    bool _auto;                 // sell the junk as soon as a trade opens
    readonly Dictionary<int, TradeSession> _served = [];     // the trade that has had its turn, for each player
    int _seat = -1;             // the player who last had the window open
    internal static volatile JunkRules? Rules;
    long _next;

    static readonly Dictionary<string, bool> None = [];
    internal static Func<string, ItemInfo?> InfoOf = _ => null;      // from the game's data, for a player in a shared game

    public (JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour) Shown => (Published, Rules?.Marks ?? None, Rules?.Weapons ?? 0, Rules?.Armour ?? 0);

    object IClanBrain<(JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour)>.Blank => (JunkView.Empty, (JunkRules?)null);

    object IClanBrain<(JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour)>.Screen
    {
        get => (Published, Rules);
        set => (Published, Rules) = ((JunkView, JunkRules?))value;
    }

    // On a player's side of a shared game
    internal static void Receive(WorldSnapshot snapshot) => Coop<(JunkView View, Dictionary<string, bool> Marks, int Weapons, int Armour)>.Receive(snapshot, got => (Published, Rules) = (got.View, new JunkRules(got.Marks, got.Weapons, got.Armour, InfoOf)));

    public void Ready(World world, bool fromSave)
    {
        if (!fromSave)
        {
            _marks.Clear();
            (_weapons, _armour, _auto) = (0, 0, false);
        }
        _served.Clear();
        Published = JunkView.Empty;
        Tell(world);
        _next = 0;
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        bool ours = false;
        foreach (var command in commands)
        {
            if (command is not JunkCommand junk) continue;
            ours = true;
            _seat = junk.Seat;
            switch (junk.What)
            {
                case Do.Refresh: Coop.Ask(world); break;
                case Do.Sell: Sell(world, junk.Seat); break;
                case Do.Junk: _marks[junk.Key] = true; break;
                case Do.Keep: _marks[junk.Key] = false; break;
                case Do.Weapons: _weapons = junk.Grade; break;
                case Do.Armour: _armour = junk.Grade; break;
                case Do.Flip:
                    if (Rules is { } rules) _marks[junk.Key] = !rules.Junk(junk.Key);
                    break;
                case Do.Auto: _auto = junk.Grade == 1; break;
            }
            Tell(world);
        }
        if (!ours) return;
        Serve(world);
        Publish(world);
    }

    public void SlowWorld(World world)
    {
        Test(world);
        if (Rules is null) Tell(world);
        Serve(world);
        if ((Wanted || Coop.Asked) && Environment.TickCount64 >= _next) Publish(world);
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

    // The same rules for the tooltip, which runs outside the simulation
    void Tell(World world)
    {
        if (world.SystemOf<TradeSystem>()?.Market(world) is { } market) Rules = new JunkRules(_marks.ToDictionary(), _weapons, _armour, market.Items.Info);
    }

    // In a bag and free to go. What people wear or hold in their hands is never for sale, and neither is a bag with something in it
    static bool Loose(ItemInstance item) => item.Section is "main" or "backpack_content" && !item.LockedOn && !item.IsLocked && item.Contents is not { Items.Count: > 0 };

    // ---- The shop

    sealed record Counter(TradeSystem Trade, TradeWindow Window, int Customer, int Trader, Shop Shop, Squad Squad, Market Market);

    // The trade of one player, or anyone's
    static Counter? Open(World world, int seat = -1)
    {
        if (world.SystemOf<TradeSystem>() is not { } trade) return null;
        foreach (var window in trade._windows)     // several can trade at once in a shared game
            if ((seat < 0 || window.Seat.Id == seat) && window.Open && window.Seat.Faction.Index == Clan.Faction && trade.Resolve(world, window, out int c, out int t, out var shop) && shop is not null
                && world.Squads.Find(world.Characters.Cold(t)!.SquadId) is { } squad)
                return new Counter(trade, window, c, t, shop, squad, trade.Market(world));
        return null;
    }

    // A thief who tries it gets caught, so what you stole or what's forbidden here stays in the bag
    static string WhyNot(World world, Counter at, ItemInstance item, int faction)
    {
        var terms = at.Shop.Terms;
        // Nobody buys back what was stolen from their own people
        if ((!terms.BuysStolen || item.OwnerSquad >= 0 && item.OwnerSquad == at.Squad.Id) && item.IsStolenFor(faction, at.Trade._data)) return "stolen";
        return !terms.BuysIllegal && at.Trade.IsIllegal(world, at.Market, terms, item.Record) ? "forbidden here" : "";
    }

    // Squads that run themselves, like the townspeople in the Fiefdom mod, get their orders from whoever runs them
    static bool Led(World world, CharacterCold cold) => world.Squads.Find(cold.SquadId) is not { Independent: true };

    static IEnumerable<int> Sellers(World world, Counter? at)
    {
        // The game leaves the trade open when the customer wanders off, but they can't sell anything from there
        if (at is not null) return at.Trade.Sellers(world, at.Window, at.Customer, at.Trader).Where(s => TradeSystem.InReach(world, s, at.Trader, at.Trade.Settings.PassRange) && world.Characters.Cold(s) is { } c && Clan.Mine(c) && Led(world, c)).ToList();
        var people = new List<int>();
        var table = world.Characters;
        for (int slot = 0; slot < table.HighWater; slot++)
            if (Clan.Ours(world, slot) is { IsPlayer: true, DiedTick: < 0, Inventory: not null } cold && cold.Faction == Clan.Faction && Led(world, cold)) people.Add(slot);
        return people;
    }

    static long Money(World world, Counter at) => at.Trade.ShopMoney(world, at.Squad, at.Shop, TradeSystem.PurseOf(world, at.Window, world.Characters.Cold(at.Customer)));

    static long Price(World world, Counter at, ItemInstance item, int faction) => at.Trade.Price(world, at.Window, at.Market, item, item.Quantity, true, at.Shop.Terms, faction);

    // Once for each trade, so things you buy back stay with you
    void Serve(World world)
    {
        if (!_auto) return;
        foreach (var seat in world.Players.Seats.ToList())
        {
            if (Open(world, seat.Id) is not { } at || _served.TryGetValue(seat.Id, out var last) && last == at.Window.Session || !Sellers(world, at).Any()) continue;
            _served[seat.Id] = at.Window.Session;
            Sell(world, seat.Id, quiet: true);
        }
    }

    // The dearest first, so the shop's money goes to what's worth the most
    List<(int Seller, ItemInstance Item)> Sellable(World world, Counter at, int faction) =>
        [.. Sellers(world, at).SelectMany(s => world.Characters.Cold(s)!.Inventory!.All().Where(i => Loose(i) && Junk(i) && WhyNot(world, at, i, faction) == "").Select(i => (Seller: s, Item: i)))
            .OrderByDescending(j => Price(world, at, j.Item, faction) / Math.Max(1, j.Item.Quantity))];

    void Sell(World world, int seat = -1, bool quiet = false)
    {
        if (Open(world, seat) is not { } at)
        {
            if (!quiet) Clan.Post(world, "You're not trading with a shop right now.");
            return;
        }
        int faction = Clan.Faction;
        var junk = Sellable(world, at, faction);
        if (junk.Count == 0)
        {
            if (!quiet) Clan.Post(world, Sellers(world, at).Any() ? "You have no junk this shop takes." : "Nobody is close enough to the shop.");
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
        Clan.Post(world, sold == 0 ? "The shop can't afford any of your junk." : $"Sold {(sold == 1 ? "1 thing" : $"{sold} things")} for c.{earned:N0}.{left}");
    }

    // ---- Showing it

    void Publish(World world)
    {
        _next = Environment.TickCount64 + ShowEveryMs;
        var at = Open(world, _seat) ?? Open(world);
        int faction = Clan.Faction;
        var lines = new Dictionary<string, Line>();
        int things = 0, left = 0;
        long worth = 0;
        if (at is not null)
        {
            // The same way as the sale goes, so the button says what you'll really get
            long money = Money(world, at);
            foreach (var (_, item) in Sellable(world, at, faction))
            {
                int n = at.Trade.Affordable(world, at.Window, at.Market, item, item.Quantity, true, at.Shop.Terms, faction, money - worth);
                if (n > 0) worth += at.Trade.Price(world, at.Window, at.Market, item, n, true, at.Shop.Terms, faction);
                (things, left) = (things + n, left + item.Quantity - n);
            }
        }
        foreach (int seller in Sellers(world, at))
            foreach (var item in world.Characters.Cold(seller)!.Inventory!.All())
            {
                if (!Loose(item)) continue;
                string key = KeyOf(item), why = at is null ? "" : WhyNot(world, at, item, faction);
                bool junk = Junk(item);
                long price = at is null || why != "" ? 0 : Price(world, at, item, faction);
                lines[key] = lines.TryGetValue(key, out var line)
                    ? line with { Count = line.Count + item.Quantity, Price = line.Price + price, WhyNot = why == "" ? line.WhyNot : why }
                    : new Line(key, ShopQuality.LabelWithGrade(item).Trim(), item.Quantity, junk, price, why);
            }
        string shop = at is null ? "" : world.ShownName(world.Characters.Cold(at.Trader)!, ShownPlace.Window);
        bool far = at is not null && !Sellers(world, at).Any();
        Published = new JunkView([.. lines.Values.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)], _weapons, _armour, shop, at is null ? 0 : Money(world, at), things, worth, left, far, _auto);
    }

    // ---- Saving

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(2);
        w.Write(_weapons);
        w.Write(_armour);
        w.Write(_auto);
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
        (_weapons, _armour, _auto) = (0, 0, false);
        int version = r.ReadInt32();
        if (version is < 1 or > 2) return;
        (_weapons, _armour) = (r.ReadInt32(), r.ReadInt32());
        if (version > 1) _auto = r.ReadBoolean();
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

// What's junk, as of the last change. Only for reading
sealed record JunkRules(Dictionary<string, bool> Marks, int Weapons, int Armour, Func<string, ItemInfo?> Info)
{
    // The same key JunkSystem gives an item. Null for things that can't be marked
    public string? KeyOf(string record, int level)
    {
        if (Info(record) is not { } info) return null;
        int grade = ShopQuality.HasQuality(info.Type) ? ShopQuality.GradeOf(info.Type, ItemInstance.GearLevelOf(info.Type, level)) : -1;
        return record + "|" + grade;
    }

    public bool Junk(string key)
    {
        if (Marks.TryGetValue(key, out bool junk)) return junk;
        int cut = key.LastIndexOf('|');
        if (cut < 0 || !int.TryParse(key.AsSpan(cut + 1), out int grade) || grade < 0 || Info(key[..cut]) is not { } info) return false;
        return info.Type switch
        {
            FcsRecordType.Weapon or FcsRecordType.Crossbow => grade <= Weapons,
            FcsRecordType.Armour => grade <= Armour,
            _ => false,
        };
    }
}
