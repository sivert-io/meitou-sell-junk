using System.Globalization;
using System.Numerics;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud;
using Meitou.Game.Ui.Kit;
using Meitou.Modding;

namespace SellJunk;

// The bin on the pictures of junk in bags and chests, and the middle click that marks things.
// The game has no way to add either, so this hooks into its own code. If that code changes, both stay off and the key still works
static class ItemMarks
{
    static ModContext? _context;
    static Action<string>? _flip;
    static PlayerInterface? _player;
    static bool _badges, _click;

    public static void Hook(ModContext context, Action<string> flip)
    {
        (_context, _flip) = (context, flip);
        _badges = Patch(AccessTools.Method(typeof(MeitouInventoryWindows), "DrawScreen"), null, nameof(AfterWindow), "The junk badge");
        _click = Patch(AccessTools.Method(typeof(PlayerInterface), "MouseDown"), nameof(BeforePress), null, "Middle click");
    }

    static bool Patch(System.Reflection.MethodInfo? method, string? before, string? after, string what)
    {
        try
        {
            if (method is null) throw new MissingMethodException("the game's method is gone");
            _context!.Harmony.Patch(method, before is null ? null : new HarmonyMethod(typeof(ItemMarks), before), after is null ? null : new HarmonyMethod(typeof(ItemMarks), after));
            return true;
        }
        catch (Exception e)
        {
            _context!.LogError($"{what} doesn't work in this version of Meitou: {e.Message}");
            return false;
        }
    }

    // With the game's Item rotation on, the middle button turns items instead
    public static bool Clicks => _click && _player is { } player && !player.Session.RotateItems;

    static string? KeyAt(PlayerInterface player, string screen, UiControl control)
    {
        var p = control.Properties;
        if (p.ContainsKey("TradeItem") || !p.TryGetValue(TooltipRuntime.ItemTipKey, out string? name)) return null;
        if (!player.TooltipRuntime.ItemTips.TryGetValue(name, out var tip) || JunkSystem.Rules?.KeyOf(tip.Record, tip.Level) is not { } key) return null;
        // What people wear is never sold
        if (p.TryGetValue("InventoryItem", out string? index) && player.InventoryWindows.WindowCharacter(screen) is { ItemGrid: { } grid }
            && int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out int at)
            && grid.Items.FirstOrDefault(i => i.Index == at) is { } item && item.Section is not ("main" or "backpack_content")) return null;
        return key;
    }

    // True when the mouse is on something people wear, which can't be marked
    public static bool OnWorn => _player is { } player && player.FaithfulScreens.HitTest(player.Mouse) is { } picked
        && picked.Control.Properties.ContainsKey("InventoryItem") && KeyAt(player, picked.Screen, picked.Control) is null;

    static void AfterWindow(KitCanvas canvas, PlayerInterface player, string screenId, IReadOnlyList<UiControl> controls, float s)
    {
        _player = player;
        if (!_badges || JunkSystem.Rules is not { } rules) return;
        try
        {
            for (int i = 0; i < controls.Count; i++)
            {
                var c = controls[i];
                if (KeyAt(player, screenId, c) is not { } key || !rules.Junk(key) || MeitouPanelHelpers.ClippedAway(c)) continue;
                if (c.Clip is { } clip) canvas.Renderer.PushClip(clip);
                Bin(canvas, c.Bounds, s);
                if (c.Clip is not null) canvas.Renderer.PopClip();
            }
        }
        catch (Exception e)
        {
            _badges = false;
            _context!.LogError("The junk badge failed: " + e);
        }
    }

    // A little bin in the top left corner
    static void Bin(KitCanvas canvas, UiRect item, float s)
    {
        float size = MathF.Min(18 * s, MathF.Min(item.Width, item.Height) * 0.84f), u = size / 18, x = item.X + 2 * s, y = item.Y + 2 * s;
        var ink = canvas.Tokens.BrassLight;
        var dark = new Vector4(0.05f, 0.04f, 0.035f, 1);
        void Box(float bx, float by, float w, float h, Vector4 colour, float round = 0) => canvas.Renderer.Rect(new UiRect(x + bx * u, y + by * u, w * u, h * u), colour, round * u);
        canvas.Renderer.Rect(new UiRect(x, y, size, size), dark with { W = 0.88f }, 3 * u, ink with { W = 0.7f }, MathF.Max(1, u));
        Box(7, 3.2f, 4, 1.6f, ink);
        Box(4, 4.8f, 10, 1.6f, ink, 0.5f);
        Box(5, 7.2f, 8, 7.6f, ink, 1);
        Box(7, 8.6f, 1, 4.8f, dark);
        Box(10, 8.6f, 1, 4.8f, dark);
    }

    // The game's own way in for a press, so the test goes the same way as a real one
    public static void TestPress() => _context!.Log($"middle click taken: {_player?.MouseDown(MouseButton.Middle, _player.Mouse, false)}");

    static bool BeforePress(PlayerInterface __instance, MouseButton button, Vector2 p, ref bool __result)
    {
        if (button != MouseButton.Middle || !_click) return true;
        _player = __instance;
        try
        {
            var player = __instance;
            if (!Clicks || !player.UiVisible || player.InventoryWindows.Held is not null || player.FaithfulScreens.HasModal || player.OverPopupOverlay(p)) return true;
            if (player.FaithfulScreens.HitTest(p) is not { } picked || KeyAt(player, picked.Screen, picked.Control) is not { } key) return true;
            _flip!(key);
            __result = true;
            return false;
        }
        catch (Exception e)
        {
            _click = false;
            _context!.LogError("Middle click failed: " + e);
            return true;
        }
    }
}
