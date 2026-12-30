![Meitou Sell Junk](images/banner.jpg)

# Meitou Sell Junk

Sell all your rusted swords with one click.

> **Early Alpha.** It's been tested in the game, but nobody has played with it for long yet. If something is off, or you want it to work differently, [open an issue](https://github.com/sivert-io/meitou-sell-junk/issues).

| | |
|---|---|
| **Website** | [mods.sivert.io/sell-junk](https://mods.sivert.io/sell-junk) |
| **Needs** | Meitou 0.51.0 or newer |
| **Tested on** | Meitou 0.59.2 |
| **License** | [PolyForm Noncommercial 1.0.0](LICENSE.md) |

An unofficial community mod for [Meitou](https://github.com/VlcekM/MeitouClient), the open-source Kenshi client. The Meitou team didn't make it and doesn't endorse it.

![The sell button under the trade window](images/sj_1_trade.jpg)

## Install

1. [Subscribe on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3866558936).
2. Enable **SellJunk** in the Meitou launcher's mod list.
3. Click **Main menu** in the launcher and load your save from there. Don't use **Continue** the first time. It loads the mods your save was made with, so this one won't be on.

![Main menu in the Meitou launcher, next to Continue](images/launcher.jpg)

Steam keeps it up to date.

<details>
<summary><b>Install without Steam</b></summary>

1. Download **SellJunk.zip** from the [latest release](https://github.com/sivert-io/meitou-sell-junk/releases/latest).
2. Unzip it into Kenshi's `mods` folder, so you get `Kenshi\mods\SellJunk\SellJunk.dll`. With Steam that's usually `C:\Program Files (x86)\Steam\steamapps\common\Kenshi\mods`.
3. Enable it and start with **Main menu**, as above.

To update, close the game and unzip the new release over the old folder. The game locks the mod while it runs.

</details>

<details>
<summary><b>Build from source</b></summary>

Needs the .NET 11 SDK. Run `.\build.ps1`. It builds the mod and copies it to Kenshi's `mods\SellJunk`. Set `KENSHI_PATH` or pass `-KenshiPath` if Kenshi isn't in Steam's default folder.

</details>

## How to use it

**1. Open the window.** Click **Mods** above the command dock in the bottom right, and then **Sell Junk**. When you're trading, you can also click **Choose** next to the sell button.

![Sell Junk in the Mods menu](images/sj_2_menu.jpg)

**2. Say what's junk.** Pick a grade for weapons and one for armour. That grade and everything worse is junk. In the list below you can tick single things.

![Rusted swords and an old hat are junk, and the rest is kept](images/sj_3_window.jpg)

**3. Or mark it in the bag.** Middle-click anything in a bag or a chest to make it junk. Middle-click it again to keep it. Junk has a little bin on its picture.

![Junk in the bags, each thing with a little bin on it](images/sj_4_mark.jpg)

**4. Sell it.** Trade with a shop and click the **Sell** button under the trade window. Did something go that you wanted to keep? Buy it back while the trade is still open.

**5. Or let it sell by itself.** Turn on **Automatic** in the window, and your junk is sold as soon as you trade with a shop.

## Good to know

- Everyone's bags at once. You don't have to switch between people.
- Best things first. If the shop is short on money, the most expensive junk goes first.
- Won't get you in trouble. Things you stole from them, and things they don't allow, stay in the bag.
- Never sells what you wear. Only loose things in bags are sold. Locked items and bags with something in them stay too.
- It needs the Meitou interface, not the classic one.
- Unique items are never junk unless you say so yourself.
- If your world has Item rotation on, the middle button turns items instead. Point at the item and press Ctrl+J to mark it.
- You can change Ctrl+J in the game's controls, and set a key for the window there too.

## Something not working?

- Check that the mod is on in the launcher, and that you started with **Main menu**, not **Continue**.
- Is there no price on the button? Click **Choose** to see why. Things the shop won't take say so in the list.
- Does it say **Too far from the shop**? Somebody has to stand next to the trader.
- Does it only sell some of it? The shop ran out of money. Try the next one.
- Still stuck? [Open an issue](https://github.com/sivert-io/meitou-sell-junk/issues) with your Meitou version and what you see. A screenshot helps a lot.

<details>
<summary><b>Releasing (for maintainers)</b></summary>

- **GitHub:** push a tag like `v0.2.0`. GitHub Actions builds the mod and attaches the zip to a release.
- **Steam Workshop:** run `.\publish.ps1 -Note "What changed"` on Windows. It uploads through the Steam that's running, so there's nothing to sign in to. You need Kenshi installed. The first run creates a private item and saves its id in `workshop/id.txt` (commit it). Add `-Public` to make it public. An optional `workshop/preview.png` (under 1 MB) becomes the Workshop picture.

</details>

## License

[PolyForm Noncommercial 1.0.0](LICENSE.md). Free to use, share and change for anything noncommercial. Commercial use isn't allowed.

## My other mods

Each mod works on its own. [Get them all in one collection.](https://steamcommunity.com/sharedfiles/filedetails/?id=3861093187) Or see them all at [mods.sivert.io](https://mods.sivert.io).

[![Meitou Work Manager](https://raw.githubusercontent.com/sivert-io/meitou-work-manager/main/images/banner.jpg)](https://github.com/sivert-io/meitou-work-manager)

**[Meitou Work Manager](https://github.com/sivert-io/meitou-work-manager)**: Puts everyone in your base on the job they're best at.

[![Meitou Alt Overview](https://raw.githubusercontent.com/sivert-io/meitou-alt-overview/main/images/banner.jpg)](https://github.com/sivert-io/meitou-alt-overview)

**[Meitou Alt Overview](https://github.com/sivert-io/meitou-alt-overview)**: Hold Alt to see what every farm and machine is doing.

[![Meitou Recruit](https://raw.githubusercontent.com/sivert-io/meitou-recruit/main/images/banner.jpg)](https://github.com/sivert-io/meitou-recruit)

**[Meitou Recruit](https://github.com/sivert-io/meitou-recruit)**: Pay people to join, or turn your prisoners into recruits.

[![Meitou Item Finder](https://raw.githubusercontent.com/sivert-io/meitou-item-finder/main/images/banner.jpg)](https://github.com/sivert-io/meitou-item-finder)

**[Meitou Item Finder](https://github.com/sivert-io/meitou-item-finder)**: Type a name, and every chest, machine and person that has it lights up.

[![Meitou Alarm Bell](https://raw.githubusercontent.com/sivert-io/meitou-alarm-bell/main/images/banner.jpg)](https://github.com/sivert-io/meitou-alarm-bell)

**[Meitou Alarm Bell](https://github.com/sivert-io/meitou-alarm-bell)**: Ring a bell when raiders come. Fighters take their posts, everyone else hides.

[![Meitou Raid Warning](https://raw.githubusercontent.com/sivert-io/meitou-raid-warning/main/images/banner.jpg)](https://github.com/sivert-io/meitou-raid-warning)

**[Meitou Raid Warning](https://github.com/sivert-io/meitou-raid-warning)**: See who's coming to your base, how many they are and when they get there.

[![Meitou Auto Equip](https://raw.githubusercontent.com/sivert-io/meitou-auto-equip/main/images/banner.jpg)](https://github.com/sivert-io/meitou-auto-equip)

**[Meitou Auto Equip](https://github.com/sivert-io/meitou-auto-equip)**: One click, and everyone puts on the best gear you own.

[![Meitou Shop](https://raw.githubusercontent.com/sivert-io/meitou-shop/main/images/banner.jpg)](https://github.com/sivert-io/meitou-shop)

**[Meitou Shop](https://github.com/sivert-io/meitou-shop)**: People from the towns near you come to your base and buy your stuff.

[![Meitou Rescuer](https://raw.githubusercontent.com/sivert-io/meitou-rescuer/main/images/banner.jpg)](https://github.com/sivert-io/meitou-rescuer)

**[Meitou Rescuer](https://github.com/sivert-io/meitou-rescuer)**: Your wounded get carried to a bed.

[![Meitou Stock Warning](https://raw.githubusercontent.com/sivert-io/meitou-stock-warning/main/images/banner.jpg)](https://github.com/sivert-io/meitou-stock-warning)

**[Meitou Stock Warning](https://github.com/sivert-io/meitou-stock-warning)**: Tells you before the food runs out.

[![Meitou Unload](https://raw.githubusercontent.com/sivert-io/meitou-unload/main/images/banner.jpg)](https://github.com/sivert-io/meitou-unload)

**[Meitou Unload](https://github.com/sivert-io/meitou-unload)**: Everyone empties their bags into the right chests.
