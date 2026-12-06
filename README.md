# Antique Trading Simulator

A single-player trading game set in Victorian Britain, 1884. You take over a small antique shop and have two
years to grow it into one of the leading antique houses in Europe — by buying, restoring and
reselling antiques, fulfilling clients' orders, bidding at auctions and reading the news before your
competitors do.


---

## Download & play

**You don't need Unity to play.** Ready-to-run builds are published on the
[**Releases page**](https://github.com/Gikii/antique-trading-simulator/releases/latest).

1. Open the [latest release](https://github.com/Gikii/antique-trading-simulator/releases/latest) and
   download the ZIP for your system from **Assets**.
2. Unpack the **whole** archive to a folder. The executable needs the files next to it — don't move
   it out on its own.
3. Start the game:

| System | How to start |
|---|---|
| **Windows** | Run `antique-trading-simulator.exe`. If SmartScreen shows *"Windows protected your PC"*, click **More info → Run anyway** (the game isn't digitally signed). |
| **macOS** | Right-click (or Ctrl-click) the app → **Open** → **Open**. Only needed the first time; a plain double-click is blocked for apps that aren't signed. |
| **Linux** | `chmod +x antique-trading-simulator.x86_64` and run `./antique-trading-simulator.x86_64`. |

Then read the [quick tutorial](#5-quick-tutorial--how-to-play). To build the game from source
instead, follow sections 1–4.

---

## Table of contents

1. [Requirements](#1-requirements)
2. [Getting the source code](#2-getting-the-source-code)
3. [Opening and running the game in Unity](#3-opening-and-running-the-game-in-unity)
4. [Building a standalone game](#4-building-a-standalone-game)
5. [Quick tutorial — how to play](#5-quick-tutorial--how-to-play)
6. [Controls](#6-controls)
7. [Saves and other files](#7-saves-and-other-files)
8. [Project structure](#8-project-structure)
9. [Automated playtests (autoplay)](#9-automated-playtests-autoplay)
10. [Troubleshooting](#10-troubleshooting)

---

## 1. Requirements

| What | Version / notes |
|---|---|
| **Unity Editor** | **6000.3.21f1** (Unity 6.3 LTS) — install it through [Unity Hub](https://unity.com/download). Use the same version; a different one forces a re-import and may upgrade the project. |
| Unity modules | Build support for the platform you want to build for (*Windows Build Support (Mono)*, *Mac Build Support*, *Linux Build Support*). The editor's own platform is included by default. |
| **Git + Git LFS** | Images, sprites and audio are stored with [Git LFS](https://git-lfs.com). Without it they arrive as small text stubs and the game has no artwork. |
| IDE (optional) | Visual Studio 2022 with the *Game development with Unity* workload, or JetBrains Rider. Only needed to edit code. |
| Python 3 (optional) | Only for the autoplay experiments in `Tools/Autoplay`. |

Render pipeline: URP 2D. Input: the new Input System. All Unity packages are listed in
`Packages/manifest.json` and are downloaded automatically by Unity on first open.

## 2. Getting the source code

```bash
git lfs install                       # once per machine
git clone https://github.com/Gikii/antique-trading-simulator.git
cd antique-trading-simulator
git lfs pull                          # make sure every LFS file was downloaded
```

> **Don't use GitHub's "Download ZIP".** The ZIP does not contain the Git LFS files, so the
> antique pictures and UI sprites would be missing.

If you cloned before installing Git LFS, run `git lfs install` and then `git lfs pull` in the
repository folder.

## 3. Opening and running the game in Unity

1. Open **Unity Hub → Projects → Add → Add project from disk** and choose the cloned folder.
2. If Hub warns about the editor version, install **6000.3.21f1** and open the project with it.
3. The first opening takes several minutes — Unity imports every asset and builds the `Library/`
   folder (it is not stored in the repository).
4. In the **Project** window open `Assets/_Project/Scenes/MainMenu.unity`.
5. Press **Play** (▶). The main menu appears; choose **New Game**.

You can also start directly from `Assets/_Project/Scenes/Main.unity` — it then begins a new game
straight away, without the main menu.

The game is designed for **1920 × 1080**. In the **Game** view choose the *Full HD (1920x1080)*
aspect so the layout looks as it will in a build.

## 4. Building a standalone game

1. **File → Build Profiles** (in older Unity: *Build Settings*).
2. Pick your platform (Windows, macOS or Linux) and, if it is not active yet, click **Switch Platform**.
3. Check that the scene list contains, in this order:
   1. `Assets/_Project/Scenes/MainMenu.unity`
   2. `Assets/_Project/Scenes/Main.unity`
4. Click **Build**, choose an **empty** output folder (e.g. `Build/` — it is git-ignored) and wait.
5. Run the executable from that folder (`antique-trading-simulator.exe` on Windows).

The game starts in full screen. Notes about builds:

* The debug time controls (pause, speed ×1/×2/×4, skip a week) are **only shown in the editor and in
  Development Builds**. Tick **Development Build** in the build profile if you want them for testing.
  In a normal build time runs on its own and pauses while the pause menu or a dialog is open.
* The `ATS_DIAGNOSTICS` scripting define is set for desktop platforms (Player Settings → Other Settings →
  Scripting Define Symbols), so builds record economy diagnostics (CSV files, see
  [section 7](#7-saves-and-other-files)). Start the game with `-noDiagnostics` or remove the define
  to turn this off.

### Publishing a release (for maintainers)

1. Make a normal (not Development) build for each platform, with `ATS_DIAGNOSTICS` removed.
2. Zip the **whole contents** of each build folder — the executable together with its `*_Data` folder
   and `UnityPlayer` library — e.g. `AntiqueTradingSimulator-v1.0-Windows.zip`.
3. On GitHub: **Releases → Draft a new release**, create a tag (e.g. `v1.0`), add a short changelog,
   attach the ZIPs under *Attach binaries* and click **Publish release**.

Builds are attached to releases only — never commit them to the repository.

---

## 5. Quick tutorial — how to play

### Goal

The campaign starts on **Monday, 21 April 1884** and lasts **104 weeks (two years)**. When it ends,
every trader — you and the NPC dealers — is ranked by a score built from:

* **Wealth** — your cash,
* **Collection value** — the market value of the antiques you own,
* **Contracts fulfilled**,
* **Reputation**,
* **Market share**.

The *Company* screen shows your current score and position at any time, so you always know which
area needs work. After the final ranking you may keep playing freely (sandbox).

### Time

One in-game **week lasts about 2.5 minutes** of real time. Each week the market moves on: NPCs trade,
new listings appear, shipments arrive, events start and end and weekly costs are paid. Time stops
while a dialog or the pause menu (**Esc**) is open, so you can think a purchase over calmly.

### The screen

* **Top bar (HUD)** — date and week (e.g. *Week 23 / 104*), cash, wealth, reputation and market share.
* **Navigation** — Market, Collection, Auctions, Contracts, Company, News & Events.
* **Info bar (bottom)** — what is on the way (transports), warehouse space, news and current events.
  Click a tab to expand it.
* Hover over values and icons to see **tooltips** explaining them.

### Your first weeks — step by step

**1. Look around the market (Market).**
The market is a board of individual listings. Each antique has a type (clock, painting, furniture,
porcelain, coin, sculpture…), a century, a country of origin and a **condition**. Instead of one
fixed price you see the **asking price** next to the **estimated market value**, recent prices,
the demand trend and how many similar pieces are on offer. Use search and the filters to narrow
the list. A piece offered well below its value is a bargain — but NPCs see the board too and may buy
it first.

**2. Buy something.**
Click **Buy**. In the dialog choose a transport service:

| Service | Cost | Speed | Risk of damage |
|---|---|---|---|
| Economy | lowest | slowest | highest |
| Standard | medium | medium | medium |
| Express | highest | fastest | lowest |

Delivery time also depends on the distance (local, domestic, international) and on the season —
winter weather can delay a shipment. The antique is yours at once, but it arrives in your warehouse
only after the transport ends; until then it is **In transit** and can't be sold. Every owned antique
(also in transit) takes a **warehouse slot** — you start with 8.

**3. Sell at a profit (Collection).**
When the antique arrives you have two ways to sell it:

* **Sell now** — instant sale to the market at a wholesale price (below value). Quick cash.
* **List on market** — you set the price yourself and wait for a buyer. Better margin, but it can take
  weeks, the piece keeps its warehouse slot meanwhile, and a market fee is charged on the sale.

**4. Restore damaged pieces.**
In the Collection, **Restore** sends an antique to a workshop. Better condition = higher value.
There are three workshops: a cheap and quick *Local Workshop* (which sometimes fails), a
*Certified Conservator*, and the *Master Workshop*, which almost never fails but needs reputation.
The dialog shows the fee, the time and the expected profit before you decide.

**5. Read the news (News & Events).**
Events — an exhibition, a collection being sold off, a blocked canal — change the supply of and
demand for certain antiques. They reach traders as **official news**, **rumours** (which may be
false) or **leaks** before the official announcement. Prices change only when traders react, so
whoever learns first and acts first earns the most. The calendar shows announced upcoming events.
Later on you can **create events yourself** (e.g. organise an exhibition of one category) or
**spread a rumour** — but a fake rumour traced back to you costs reputation.

**6. Take contracts (Contracts).**
Clients order antiques with given properties (e.g. *2 × XVIII-century French clocks*) by a deadline.
Accept an order, collect matching pieces and hand them in for a reward above their market value.
Contracts are all-or-nothing, and failing one costs reputation (more for bigger contracts). At first
you can hold only **2** contracts at a time.

**7. Bid at auctions (Auctions).**
An auction is held every 3 weeks with 4 lots; the catalogue is published in advance so you can
prepare. When the session starts a **Join** banner appears for **15 real seconds**. If you join, the
lots are auctioned live against NPC bidders — raise your bid or let the lot go. The final cost is the
hammer price plus the buyer's premium and shipping. If you don't join, the auction runs without you.
Auction results feed back into the market: a high hammer price raises interest in that type.

**8. Develop your company (Company).**
The Company screen has four tabs: *Overview* (score and competitors), *Finances* (income and expenses),
*Reputation* (your tier and what it unlocks) and *Development* — upgrades:

| Upgrade | What it gives |
|---|---|
| Warehouse | more storage slots |
| Information Network | more and earlier news, rumours and leaks |
| Logistics | cheaper and faster transport |
| Experts | better appraisals, help judging how reliable news is |
| Conservators | cheaper and faster restoration |
| Staff | more contracts at once, lower market fee |

Upgrades are cheap to buy, but most of them come with **weekly wages or rent**. Check your weekly
costs before expanding — unpaid wages make staff leave.

**Reputation** grows when you sell antiques on the market and fulfil contracts, and drops with failed
contracts and fake rumours traced back to you. Its tiers — *Local Shop → Local Dealer → Known Dealer → Recognised Dealer →
Renowned Dealer → Elite House* — unlock better clients, the Master Workshop and higher upgrade levels.

### Tips

* Look at the difference between the asking price and the estimated value, not at the price alone.
* Keep some cash for weekly costs and for sudden bargains.
* A free warehouse slot is needed **at the moment of purchase** — sell or list before you buy more.
* Expensive, international pieces travel long; a cheaper transport may arrive damaged.
* Buying up many pieces of one category raises its demand and price — you can move the market yourself.
* Accept contracts you can actually fill; check what is on the market first.

---

## 6. Controls

The game is played with the mouse.

| Key | Action |
|---|---|
| **Esc** | Open / close the pause menu (save, load, settings, main menu, quit); closes an open dialog |
| Mouse wheel | Scroll lists |
| Hover | Tooltips |

Debug time controls (editor / Development Build only) are next to the clock in the top bar:
pause/resume, speed ×1 / ×2 / ×4 and **skip to the next week**.

## 7. Saves and other files

* **3 manual save slots** — Esc → *Save game*.
* **3 autosave slots** — autosave every in-game week by default; the interval can be changed or
  autosave switched off in **Settings**.
* **Continue** in the main menu loads the most recent save.

Saves are stored in Unity's `persistentDataPath`, in the `saves` folder:

| System | Location |
|---|---|
| Windows | `%USERPROFILE%\AppData\LocalLow\DefaultCompany\antique-trading-simulator\saves` |
| macOS | `~/Library/Application Support/DefaultCompany/antique-trading-simulator/saves` |
| Linux | `~/.config/unity3d/DefaultCompany/antique-trading-simulator/saves` |

Diagnostics CSVs (when recording is on) go to the `diagnostics` folder next to `saves`.

## 8. Project structure

```
Assets/_Project/
├── Scenes/          MainMenu.unity, Main.unity
├── Scripts/         game code (C#), one folder per system
├── Data/Resources/  ScriptableObjects: 99 antique types, 145 events, 8 NPC profiles, settings
├── Prefabs/UI/      UI prefabs
└── Art/             sprites, UI graphics, fonts
Tools/Autoplay/      batch playtests (Python runner + experiment definitions)
```

Main systems in `Assets/_Project/Scripts/`:

| Folder | Responsibility |
|---|---|
| `Core` | time (weeks, ticks, calendar), money (£/s), IDs, save serialisation |
| `Market` | antique definitions and instances, listings, supply/demand per type |
| `Economy` | `EconomyManager`, `PriceEngine`, traders' inventories and ledgers |
| `Agents` | NPC traders, behaviour profiles (speculator, investor, museum…), the player trader |
| `Events`, `News` | market events, their effects, news/rumour delivery, fake rumours |
| `Dependency` | links between antique categories (demand spreading to related types) |
| `Seasons` | seasonal market rhythm and transport weather |
| `Logistics` | transport and warehouse |
| `Restoration` | restoration workshops |
| `Contract` | client orders |
| `Auctions` | auction house and live bidding |
| `Company` | upgrades, reputation, scoring, campaign end |
| `Saving` | save slots, autosave, main menu ↔ game transitions |
| `UI` | all views, dialogs, HUD and info bar |
| `Diagnostics`, `Autoplay` | economy telemetry (CSV) and the bot player used for balancing |

Game numbers (prices, chances, costs) live in ScriptableObjects or in the settings classes, and UI
texts are generated from them, so the UI and the logic can't drift apart.

## 9. Automated playtests (autoplay)

To tune the economy without playing by hand, the game can be played by a bot at full speed and record
detailed CSVs. See [`Tools/Autoplay/README.md`](Tools/Autoplay/README.md). In short:

1. Unity: **Tools → Antique Trading Simulator → Autoplay → Build autoplay player**.
2. `python Tools/Autoplay/run_experiments.py --only quick --workers 1`

## 10. Troubleshooting

| Problem | Fix |
|---|---|
| Pink/missing images, errors about invalid PNG files | Git LFS files weren't downloaded: `git lfs install` and `git lfs pull`, then reopen the project. |
| Unity asks to upgrade the project | You are on a different editor version — open it with 6000.3.21f1. |
| Many compile errors after the first open | Wait until the package import finishes; if it persists close Unity, delete the `Library/` folder and open the project again. |
| Play from `Main.unity` doesn't show the main menu | Start from `MainMenu.unity`. |
| No pause / speed buttons in a build | They are debug-only; make a Development Build. |
