using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud;
using Meitou.Modding;
using Meitou.Simulation;

namespace SellJunk;

// The list of what everyone carries with a button on each line, and a small panel that shows up while you're in a shop
sealed class JunkWindow(ModContext context) : IUiExtension
{
    const string Id = "junk";
    const float Width = 620, Height = 600, DockW = 330, DockH = 44;

    static readonly string[] Weapons = ["None", "Rusted", "Refitted", "Catun", "Mk"], Armour = ["None", "Prototype", "Shoddy", "Standard", "High"];

    // For testing: with MEITOU_JUNK_TEST=1 a file named mark.txt counts as the key, and middle.txt as a middle click
    static readonly bool Testing = Environment.GetEnvironmentVariable("MEITOU_JUNK_TEST") == "1";

    bool _noWindow, _broken, _trading;
    long _asked;
    (string Key, string Name, long At) _pointed;        // the item under the mouse, from its tooltip

    string IUiExtension.Id => "selljunk";

    void IUiExtension.Register(UiRegistration registration) => registration.AddItemTooltipLines(Tooltip);

    public void Register()
    {
        foreach (string name in new[] { Id, "mod:" + context.Id + ":" + Id })
            context.MeitouUi.AddPanel(name, new MeitouPanelOptions("Sell Junk", Width, Height), (_, canvas, rect) => DrawSafely(canvas, rect));
        ModMenu.Add(context, "junk", 16, quick: false, (canvas, rect, _) =>
        {
            bool pressed = canvas.Button("junk-pill", rect, "Sell Junk", selected: context.Interface.IsWindowOpen(Id), tooltip: "Choose what's junk, and sell all of it at once in a shop");
            if (pressed) Toggle();
            return pressed;
        });
        context.MeitouUi.AddHudDock("shop", new MeitouDockOptions("Sell Junk", DockW, DockH, HudAnchor.BottomCenter, 0, -300)
        {
            Measure = _ => _trading && !context.Interface.IsWindowOpen(Id) ? new Vector2(DockW, DockH) : null,
        }, (_, canvas, rect) => Dock(canvas, rect));
    }

    public void Toggle()
    {
        if (context.Interface.IsWindowOpen(Id)) context.Interface.CloseWindow(Id);
        else if (!context.Interface.OpenWindow(Id)) _noWindow = true;
    }

    public void Frame(ModFrame frame)
    {
        if (_noWindow)
        {
            _noWindow = false;
            frame.Notify(context.MeitouUi.Active ? "Sell Junk can't open its window. Meitou's log.txt says why." : "Sell Junk only works with the Meitou interface, not the classic one.", error: true);
        }
        if (Testing && Asked("mark.txt")) Mark();
        if (Testing && Asked("middle.txt")) ItemMarks.TestPress();
        bool trading = frame.Snapshot.Trade is not null;
        bool changed = trading != _trading;
        if (changed) _asked = 0;
        _trading = trading;
        bool open = context.Interface.IsWindowOpen(Id);
        JunkSystem.Wanted = open || _trading;
        if (!open) _broken = false;
        // The simulation's own turns don't come while paused
        if ((JunkSystem.Wanted || changed) && frame.Paused && Environment.TickCount64 - _asked > 500)
        {
            _asked = Environment.TickCount64;
            Send(Do.Refresh);
        }
    }

    bool Asked(string file)
    {
        string path = Path.Combine(context.Folder, file);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    public ModKeyAction? MarkKey;

    // What to press on an item, "" when there is nothing
    string KeyName => ItemMarks.Clicks ? "Middle-click" : MarkKey?.Keys is { Count: > 0 } keys ? keys[0].DisplayName() : "";

    public void Flip(string key) => Send(Do.Flip, key);

    // Turns whatever the mouse is on into junk, or back
    public void Mark()
    {
        if (_pointed.Key is null || Environment.TickCount64 - _pointed.At > 400) return;
        Send(Do.Flip, _pointed.Key);
    }

    IEnumerable<UiItemTooltipLine> Tooltip(UiItemTooltipContext item)
    {
        if (item.Owner is null || JunkSystem.Rules is not { } rules || rules.KeyOf(item.Record, item.Level) is not { } key || ItemMarks.OnWorn) return [];
        _pointed = (key, item.Name, Environment.TickCount64);
        return [new UiItemTooltipLine(rules.Junk(key) ? "Junk" : "Not junk", KeyName.Length > 0 ? KeyName + " to change" : null)];
    }

    void Send(Do what, string key = "", int grade = -1) => context.Enqueue(new JunkCommand(what, key, grade) { Tick = context.Tick });

    static string Things(int n) => n == 1 ? "1 thing" : $"{n} things";

    void SellButton(IMeitouCanvas c, UiRect r, JunkView view)
    {
        bool can = view.Shop.Length > 0 && view.Things > 0;
        string text = view.Shop.Length == 0 ? "Sell junk" : view.Far ? "Too far from the shop" : view.Things == 0 ? "No junk to sell" : $"Sell {Things(view.Things)} for c.{Math.Min(view.Worth, view.ShopMoney):N0}";
        string tip = view.Shop.Length == 0 ? "Trade with a shop first" : view.Far ? "Someone has to stand next to the trader" : view.Worth > view.ShopMoney ? $"Your junk is worth c.{view.Worth:N0}, but {view.Shop} only has c.{view.ShopMoney:N0}. The dearest things go first"
            : "Sells all your junk, from everyone near the shop. You can buy it back while the trade is open";
        if (c.PaperButton("sell", r, text, disabled: !can, tooltip: tip)) Send(Do.Sell);
    }

    void Dock(IMeitouCanvas c, UiRect r)
    {
        float s = c.Scale, pad = 7 * s, side = 96 * s;
        SellButton(c, new UiRect(r.X + pad, r.Y + pad, r.Width - side - 3 * pad, r.Height - 2 * pad), JunkSystem.Published);
        if (c.Button("choose", new UiRect(r.X + r.Width - side - pad, r.Y + pad, side, r.Height - 2 * pad), "Choose", tooltip: "Choose what's junk")) Toggle();
    }

    // The game keeps a window shut for good once drawing it fails, so a failure stays in here
    void DrawSafely(IMeitouCanvas c, UiRect r)
    {
        if (!_broken)
        {
            try
            {
                Draw(c, r);
                return;
            }
            catch (Exception e)
            {
                _broken = true;
                context.LogError("The window failed: " + e);
            }
        }
        float s = c.Scale;
        c.Text("Something went wrong. Close this and open it again.", r.X + 10 * s, r.Y + 30 * s, 12, c.Tokens.BadBright);
        c.Text("If it keeps happening, send me Meitou's log.txt.", r.X + 10 * s, r.Y + 50 * s, 12, c.Tokens.GreyedBright);
    }

    void Draw(IMeitouCanvas c, UiRect r)
    {
        var view = JunkSystem.Published;
        var t = c.Tokens;
        float s = c.Scale, pad = 12 * s, x = r.X + pad, y = r.Y + 9 * s, w = r.Width - 2 * pad;
        Look.Heading(c, "Always junk: this grade and everything worse", x, y);
        y += 19 * s;
        y = Rule(c, "Weapons", Weapons, view.Weapons, Do.Weapons, x, y, w);
        y = Rule(c, "Armour", Armour, view.Armour, Do.Armour, x, y, w) + 9 * s;

        Look.Heading(c, "What your people carry: tick what's junk", x, y);
        Look.Right(c, ItemMarks.Clicks ? "Or middle-click an item in a bag or chest" : KeyName.Length > 0 ? $"Or point at an item and press {KeyName}" : "", x + w, y, 11, t.GreyedBright);
        y += 19 * s;
        float foot = r.Y + r.Height - 46 * s;
        List(c, view, new UiRect(x, y, w, foot - 10 * s - y));

        // The switch on the left, the button that does the job on the right
        c.Rule(x, foot, w, soft: true);
        float auto = 118 * s, sell = 230 * s, by = foot + 9 * s, bh = 32 * s;
        if (c.StanceToggle("auto", new UiRect(x, by, auto, bh), "Automatic", view.Auto, tooltip: view.Auto ? "Your junk is sold as soon as you trade with a shop. Press to sell it yourself" : "Press to sell your junk as soon as you trade with a shop")) Send(Do.Auto, "", view.Auto ? 0 : 1);
        SellButton(c, new UiRect(x + w - sell, by, sell, bh), view);
        c.Text(Look.Fit(c, view.Shop.Length == 0 ? "Trade with a shop to sell it" : $"{view.Shop} has c.{view.ShopMoney:N0}", w - auto - sell - 26 * s, 12), x + auto + 13 * s, by + 10 * s, 12, t.GreyedBright);
    }

    float Rule(IMeitouCanvas c, string what, string[] names, int chosen, Do rule, float x, float y, float w)
    {
        float s = c.Scale, label = 74 * s, h = 26 * s;
        c.Text(what, x, y + 6 * s, 12, c.Tokens.Main);
        int pressed = Look.Options(c, what, new UiRect(x + label, y, w - label, h), [.. names.Select((name, i) => (name, (string?)(i == 0 ? $"No {what.ToLowerInvariant()} is junk unless you say so below" : i == 1 ? $"{name} {what.ToLowerInvariant()} is junk" : $"{name} {what.ToLowerInvariant()} and everything worse is junk")))], chosen + 1);
        if (pressed >= 0) Send(rule, "", pressed - 1);
        return y + h + 7 * s;
    }

    void List(IMeitouCanvas c, JunkView view, UiRect r)
    {
        float s = c.Scale, side = 72 * s;
        var t = c.Tokens;
        if (view.Lines.Count == 0)
        {
            c.Well(r);
            c.Text("Nobody carries anything loose.", r.X + 12 * s, r.Y + 12 * s, 13, t.PaperLight);
            c.Text("What your people pick up shows up here, and you choose what to sell.", r.X + 12 * s, r.Y + 32 * s, 12, t.GreyedBright);
            return;
        }
        Look.List(c, "things", r, view.Lines.Count, 27 * s, (i, row) =>
        {
            var line = view.Lines[i];
            if (Look.TickRow(c, "line" + i, row, "Junk", line.Junk, tooltip: line.Junk ? "This gets sold. Press to keep it" : "This stays with you. Press to make it junk")) Send(line.Junk ? Do.Keep : Do.Junk, line.Key);
            float ty = row.Y + (row.Height - 13 * s) / 2, right = row.X + row.Width - side - 16 * s;
            string end = line.WhyNot.Length > 0 ? line.WhyNot : line.Price > 0 ? $"c.{line.Price:N0}" : "";
            float wide = Look.Right(c, end, right, ty, 12, line.WhyNot.Length > 0 ? t.BadBright : t.BrassLight);
            c.Text(Look.Fit(c, line.Count > 1 ? $"{line.Name} x{line.Count}" : line.Name, right - wide - row.X - 24 * s, 12), row.X + 10 * s, ty, 12, line.Junk ? t.PaperLight : t.Main);
        });
    }
}
