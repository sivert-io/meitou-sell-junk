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
        if (c.Button("sell", r, text, selected: can, disabled: !can, tooltip: tip)) Send(Do.Sell);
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
        float s = c.Scale, pad = 10 * s, x = r.X + pad, y = r.Y + 4 * s, w = r.Width - 2 * pad;
        y = Rule(c, "Weapons", Weapons, view.Weapons, Do.Weapons, x, y, w);
        y = Rule(c, "Armour", Armour, view.Armour, Do.Armour, x, y, w) + 4 * s;
        c.Text("Everything in this grade or worse is junk. For single things, use the buttons" + (ItemMarks.Clicks ? ", or middle-click an item in a bag or chest." : KeyName.Length > 0 ? $", or point at an item and press {KeyName}." : "."), x, y, 11, c.Tokens.GreyedBright);
        y += 20 * s;
        float foot = 34 * s;
        List(c, view, new UiRect(x, y, w, r.Y + r.Height - foot - 14 * s - y));
        float by = r.Y + r.Height - foot - 6 * s;
        SellButton(c, new UiRect(x, by, 260 * s, foot), view);
        float auto = 110 * s;
        if (c.Button("auto", new UiRect(x + w - auto, by, auto, foot), "Automatic", selected: view.Auto, tooltip: view.Auto ? "Your junk is sold as soon as you trade with a shop. Press to sell it yourself" : "Press to sell your junk as soon as you trade with a shop")) Send(Do.Auto, "", view.Auto ? 0 : 1);
        c.Text(c.FitText(view.Shop.Length == 0 ? "Trade with a shop to sell it" : $"{view.Shop} has c.{view.ShopMoney:N0}", w - auto - 285 * s, 12), x + 272 * s, by + 10 * s, 12, c.Tokens.Main);
    }

    float Rule(IMeitouCanvas c, string what, string[] names, int chosen, Do rule, float x, float y, float w)
    {
        float s = c.Scale, label = 80 * s, gap = 4 * s, bw = (w - label) / names.Length - gap, h = 26 * s;
        c.Text(what, x, y + 6 * s, 12, c.Tokens.Main);
        for (int i = 0; i < names.Length; i++)
            if (c.Button(what + i, new UiRect(x + label + i * (bw + gap), y, bw, h), names[i], selected: chosen == i - 1,
                tooltip: i == 0 ? $"No {what.ToLowerInvariant()} is junk unless you say so below" : i == 1 ? $"{names[i]} {what.ToLowerInvariant()} is junk" : $"{names[i]} {what.ToLowerInvariant()} and everything worse is junk")) Send(rule, "", i - 1);
        return y + h + 5 * s;
    }

    void List(IMeitouCanvas c, JunkView view, UiRect r)
    {
        float s = c.Scale, rowH = 28 * s, gap = 2 * s, side = 74 * s;
        var t = c.Tokens;
        if (view.Lines.Count == 0)
        {
            c.Text("Nobody carries anything loose.", r.X + 8 * s, r.Y + 8 * s, 12, t.GreyedBright);
            return;
        }
        float content = view.Lines.Count * (rowH + gap) + gap, offset = c.BeginScrollWell("things", r, content);
        try
        {
            for (int i = 0; i < view.Lines.Count; i++)
            {
                var line = view.Lines[i];
                float y = r.Y + gap + i * (rowH + gap) - offset, right = r.X + r.Width - 16 * s;
                if (y < r.Y - 1 || y + rowH > r.Y + r.Height + 1) continue;     // the game's buttons ignore the well's clip, so only whole rows
                if (c.Button("line" + i, new UiRect(right - side, y, side, rowH), line.Junk ? "Junk" : "Keep", selected: line.Junk,
                    tooltip: line.Junk ? "This gets sold. Press to keep it" : "This stays with you. Press to make it junk")) Send(line.Junk ? Do.Keep : Do.Junk, line.Key);
                string end = line.WhyNot.Length > 0 ? line.WhyNot : line.Price > 0 ? $"c.{line.Price:N0}" : "";
                float ew = c.MeasureText(end, 12), text = right - side - 10 * s - ew;
                c.Text(end, text, y + 7 * s, 12, line.WhyNot.Length > 0 ? t.BadBright : t.BrassLight);
                c.Text(c.FitText(line.Count > 1 ? $"{line.Name} x{line.Count}" : line.Name, text - r.X - 18 * s, 12), r.X + 8 * s, y + 7 * s, 12, line.Junk ? t.BrassLight : t.Main);
            }
        }
        finally { c.EndScrollWell(); }
        ScrollBar(c, r, content, offset);
    }

    static void ScrollBar(IMeitouCanvas c, UiRect well, float content, float offset)
    {
        float most = content - well.Height;
        if (most <= 1) return;
        float s = c.Scale, track = MathF.Max(16, well.Height - 8), thumb = Math.Clamp(track * well.Height / content, MathF.Min(track, 20), track);
        float x = well.X + well.Width - 9 * s;
        c.Well(new UiRect(x, well.Y + 4, 6 * s, track), 3 * s);
        c.PaperCard(new UiRect(x, well.Y + 4 + offset / most * (track - thumb), 6 * s, thumb), 3 * s);
    }
}
