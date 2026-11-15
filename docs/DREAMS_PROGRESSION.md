# Dreams progression

The `dreams` branch implements the first twenty floors using the existing run server, floor journal, inventory boundary and arena generator. Current awakening, permanent purchases, boss skill receipts and generator-16 population rules are documented in [DREAMS_AWAKENING_PROGRESSION.md](DREAMS_AWAKENING_PROGRESSION.md).

## Floors and exits

`DreamProgression` is the shared floor policy. Floors divisible by ten are boss challenges; other multiples of five are wave challenges. Both use the existing open arena geometry. Other floors use the procedural dungeon. A dungeon creates only the descent candle. Milestone floors also create the spinning top. Both arena exits remain locked until the journal records victory. The server applies this policy even to direct wake/descent RPCs and administrative transition requests.

The saved challenge includes its complete enemy plan, active wave, spawned/dead flags, completed waves, boss identity/reward and final completion flag. Only the active wave is instantiated. New wave positions are on the arena's flat central pad, at least eight metres from the player's current server position (twelve for bosses). Bosses prefer the planner's BossSpawn marker; alternatives stay within eight metres of it to leave room for their body. If the player occupies that pad, spawning waits for a safe position. Ordinary-world boss defeat keys and boss events are disabled on dream creature instances; native combat, animations, abilities and sounds remain in use. Attack factories and every resume of the native summon coroutine propagate the dream identity to projectiles, roots and summoned objects for cleanup/isolation.

## Fragments

Each ordinary enemy has one deterministic server death roll with `Min(100, floor / 10 + 1)` percent probability. Death and its result share an atomic journal replacement. Intentional unload and destruction with positive health cannot award a fragment or complete a challenge. Before native teardown, the AI owner prioritizes the final ZDO update and retries a death notification without blocking. The server requires its own finite health value to be zero or lower, validates the ZDO owner, run, revision, combat grant and enemy ledger, then durably commits and acknowledges the death. Only that acknowledgement releases native teardown. An RPC cannot turn a positive server health value into a death. Replayed notifications receive an acknowledgement without another reward.

Drops are special manual pickup objects beside the dead enemy, using the registered `ReddeqUS_DreamFragment` item and Crystal model. They use the existing floor-content projection and server inventory transaction, rather than an independently persisted native `ItemDrop` ZDO. This keeps death, unpicked/taken status and inventory grants in the same journal. Unpicked fragments survive suspend/reconnect. Drops can only be collected by their run's player, near the correct floor object. Fragment items cannot be dropped or moved to another container; they stay in the dream inventory. They have no sell value or recipe.

The dream inventory is the only collected-fragment balance. Server checkpoint validation rejects fragment quantities differing from its accepted inventory, including stale inventories after a confirmed pickup. Only a successful spinning-top request creates `rewardFragments`, an immutable settlement amount, counted from the validated inventory. `DreamRewardService` credits permanent progression with its existing run-ID receipt. The ordinary inventory is restored through the existing return mechanism, so physical fragments do not leave the dream. Death forfeits them; logout, recovery and suspend do not settle them. The trance continues to display only `PlayerSorceryData.fragments`.

With AzuEPI, snapshots carry ordinary loot rows separately from the physical inventory height. Detached server transactions place new stacks only in ordinary cells, retaining native top/bottom ordering. Resume and confirmed inventory installation relocate invalid hidden cells while retaining valid equipment/quick-slot cells. The optional adapter uses the installed AzuEPI API without adding a required dependency or changing its settings. See [runtime fixes and verification](DREAMS_RUNTIME_FIXES.md).

Arena enemies are alerted by their native AI owner once geometry and combat are ready. They track the run owner's current position while retaining native line-of-sight checks for attacks. On every dream floor, enemies cannot target or damage one another, regardless of native faction or run identity. Both AI target selection and damage use the same guard. Ordinary-world faction behavior and player/instance isolation remain unchanged.

## Configuration

New authored dungeon floors now use generator 16 / content 5. Every dungeon guarantees current-tier equipment and ammunition near the start; floor 1 guarantees a weapon, food and a campfire. Every remaining feasible Loot marker rolls independently with `markerFillChance` (default .20). Category weights are 30/5/5/35/5/20, ordered Food/Weapon/Equipment/Coins/Ammunition/Utility. `maximumFinds` and `additionalChance` remain readable for historical generators and do not constrain generator 16. See [the balance implementation report](DREAMS_BALANCE_2026_11.md) for workbook decisions, catalogs, encounter guarantees and verification.

Each complete ten-floor block guarantees Merchant, Craftsman and Campfire on ordinary floors. The run persists a deterministic deadline schedule and a credited-type mask. Early random encounters count; the first-floor fire counts for block 1. The room planner and content generator consume one saved encounter decision. A missing required marker rejects/retries the layout. A historical run resumed partway through a block keeps its already generated floors; its remaining floors make feasible progress, with the full guarantee applying from its next complete block.

E collects a find or upgrades an exact-prefab equipment duplicate by one native quality level. Equipped items participate. At maximum quality or when upgrading is unsupported, the find remains available for sale. Shift+E sells ordinary finds directly for Coins. Default price is `floor(tier * (Food ? 6 : 18) * sellValueRatio)`, at least `minimumSellCoins`; defaults are .5 and 1. The confirmed price applies to the entire find, independent of stack quantity. An item/patch `sellPrice` overrides the formula; new floor finds persist the resulting price. Coins and knowledge fragments cannot be sold. The server uses its existing detached inventory, operation receipts and atomic journal replacement for all three actions.

Defaults are embedded from:

- `assets/dreams/challenges.json`: wave compositions, depth growth, exact boss floors/prefabs/rewards.
- `assets/dreams/loot.json`: biome tiers, item entries/weights/amounts, rare-roll parameters, merchant chances and the existing upgrade price tables.

To override a complete table, copy it into `BepInEx/config/UtilitySorcery/Dreams/` under the same filename. Restart the game/server after editing. Existing floor decisions are retained; changes affect newly generated floors. Saved challenges include their own boss reward and wave plan. No configuration hot reload is implemented.

Default floor 5 has three waves of 3, 4 and 5 enemies. They now include Greyling, Neck, Boar, Skeleton_Meadows_noarcher and Skeleton_Meadows: only species available by floor 5. Clearing all three waves leaves a collectible reward of five fragments at the last enemy's authoritative death position, in addition to ordinary per-kill fragment rolls. The reward and completion state share the existing atomic death journal; repeated death requests cannot award it again.

Floor 15 and later wave floors retain their previous Greyling/Neck compositions and depth growth. A wave contains at most twelve creatures; depth growth saturates at that capacity. Tables use non-overlapping `firstFloor`/`lastFloor` ranges; `lastFloor: 0` means unbounded for wave tables only. `growthPerTenFloors` adds creatures to the first group of each wave every ten floors after the growth anchor. Optional `growthFirstFloor` overrides that anchor (zero/missing retains `firstFloor`); the default 6+ range uses anchor 1 to preserve existing scaling after separating floor 5. Optional nullable `fragments` sets the reward for completing all waves and is saved as `waveFragments`; missing/null means no completion reward.

Bosses use exact configured prefab names verified against installed assets: `Eikthyr` at 10 and `gd_king` at 20. Eikthyr drops exactly ten collectible fragments, with no ordinary-enemy roll. The Elder's `fragments: null` deliberately means no configured reward yet; set an integer from zero to 1000 when balancing it. A missing boss row or prefab produces an explicit diagnostic; there is no fallback creature. Add rows for 30, 40, etc. to extend the sequence. Existing saved challenges retain their saved enemies and reward amounts; no retroactive grant or regeneration is performed.

Loot tiers default to T1/Meadows at 1–10, T2/BlackForest at 11–20, T3/Swamp at 21–30, T4/Mountain at 31–40 and T5/Plains at 41–50. Tier IDs are stable configuration identifiers; numeric levels and floor ranges must be contiguous. More tiers can be added by configuration. Merchant stock uses the current main tier; payment and upgrade rules are retained.

Each item specifies `prefab`, `category`, `weight`, `minimum`, `maximum`; optional fields are `disabled`, `optional`, `requiredMod` (BepInEx plugin GUID), `requiredPrefabs`, and `sellPrice` (whole-find override, 0 means formula). Categories are case-sensitive: `Food`, `Weapon`, `Equipment`, `Ammunition`, `Utility`. Coins retain their existing separate category and quantity rule. Item weights are relative within a category. Category weights are the six numbers in `weights`, ordered Food, Weapon, Equipment, Coins, Ammunition, Utility.

On ordinary floors only, an independent stream rolls once for a next-tier find: `nextTierBaseChance + nextTierStepChance * ((floor - 1) % 10)`, capped at one. Defaults are .02 and .01. A success reserves at most one additional loot slot after the first-floor guarantees. A rare find is omitted if authored capacity cannot fit it without violating loot/enemy guarantees. The exact resulting find and the fact of the roll are saved. Arena floors do not roll rare dungeon loot.

## Adding another mod's items

Create `BepInEx/config/UtilitySorcery/Dreams/loot-patches/10-my-mod.json`:

```json
{
  "version": 1,
  "tiers": [{
    "id": "T2",
    "items": [
      {
        "prefab": "MyMod_BronzeSword",
        "category": "Weapon",
        "weight": 5,
        "minimum": 1,
        "maximum": 1,
        "optional": true,
        "requiredMod": "author.my-mod"
      },
      { "prefab": "SwordBronze", "category": "Weapon", "weight": 20 },
      { "prefab": "KnifeCopper", "category": "Weapon", "disabled": true }
    ]
  }]
}
```

Files are applied by ordinal filename order, independent of directory enumeration order. A later file updates earlier entries by prefab/category. An invalid file fails with its filename and leaves no partially applied file. A new entry must specify weight and both quantity bounds. Adding a tier requires its `id`, `level`, `biome`, `firstFloor`, `lastFloor` and complete `items`; the same patch can adjust existing tier metadata. At least one enabled Food, Weapon, Equipment and Ammunition entry must remain in each tier. Missing optional resources are skipped with one warning per entry during catalog preparation. Missing required resources and empty guaranteed categories are errors.

Install the relevant mods and patches on the server and clients. The server prepares and validates its catalog before generating loot. Clients validate their catalog and the exact saved floor's item/creature prefabs before installing the dream character; a missing required client prefab causes safe recovery with a diagnostic instead of a disappearing item. The server's saved decisions drive floor projection and pickups.

## Saves and validation

Old test runs do not receive a migration. No permanent fragment balance, learned ability or ordinary-inventory backup is removed. The ordinary character restoration and error-preservation mechanisms remain in place. Existing layout readers are retained where they also serve recovery and fixture checks; they do not restore the old temporary currency.

Use the local SDK selected by `build.ps1`, with valid `VALHEIM_INSTALL` and `BEPINEX_PATH`:

```powershell
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-fragments
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-challenges
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-progression
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-economy
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-population
dotnet run --project tools/LocalizationChecks/LocalizationChecks.csproj -- .
```

The progression runner covers the 1–20 sequence, wave/death/reconnect ledgers, floor-5 completion reward, ten-fragment boss reward, exit rules, 4000 seeded loot generations, next-tier rates, mod resource filtering and patch order/failure. `--dream-wave-rewards` is the focused check for composition, reward timing/amount, replay rejection, saved pickup state, historical rewards and unchanged later-floor scaling. These are automated logic/protocol checks using the compiled mod and actual game assemblies. They do not establish that native boss AI, SFX or multiplayer ownership work in a running game.

In a disposable local test world and again with a dedicated server, traverse 1–20; try direct exit requests before victory; disconnect during an active wave, after boss death, before/after a fragment pickup and during the wake animation; verify remaining enemies, unpicked drops and one-time permanent settlement. Test death and ordinary logout separately, and verify that another player cannot collect the dream's drops. Check native Eikthyr/Elder movement, attacks, roots, sound, arena collision and the existing candle/top animations.

Floors 21+ still need boss rows for 30/40/50, reward balancing for the Elder and later bosses, and dedicated biome-specific wave composition/playtesting. Data support is present; missing boss definitions deliberately stop progression with a diagnostic.
