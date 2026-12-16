# Re-Fenced design

Settled in a design Q&A (Q1–Q64) and confirmed by the author on 2026-12-16. Only per-player stock (A1) is built so far.

- `Qn` tags point to the question that settled each point.
- Values marked † were filled in afterwards and are listed for confirmation at the end.

## Conventions

- **Rep** means Fence standing, the same thing as Scav rep. It runs from −7 to 15, and nothing stops scaling at 6 (Q36).
- **Anchored values** are given at rep −7, 0, 6 and 15. They change linearly between anchors on your exact rep, so 3.42 counts as 3.42 (Q42, Q44).
  - The exception is the values stored on Fence's loyalty levels (Q45). Those change at whole levels.
- **Every number is a config default.**
- **FIR** means found in raid.

## Goals

- **Fence's stock is worth checking.**
  - It starts as a treasure hunt and becomes more reliable as rep rises: half black market, half treasure hunt (Q3).
  - Fence is the one place for hard-to-get gear, but nothing is picked based on what you need (Q21, Q34).
- **Player Scav runs are more interesting and viable.**

## Architecture

- **One download, two parts (Q1, Q15):**
  - **Server part:** works on its own and covers Fence's stock, Scav gear and the rep rules.
  - **Client part:** adds the reroll button, in-raid rep messages, the corrected post-raid breakdown and the kill-penalty patch (Q39).
  - **Fika:** every player installs the client part.
- **Per-player stock:**
  - Each player has their own Fence stock (A1, done).
  - Items you sell go only into your own stock (Q14a).
  - The stock is saved and survives server restarts (Q14b).
  - Fence's offers stay off the flea market (Q14c).
- **Save file:** one small file per profile holds that player's stock and milestone flags (Q48).

## Item ranking and tiers (C1)

- **Score:** the flea price, or the handbook price for items with no flea price (Q4).
- **Ammo:** ranked by penetration across all calibers (Q63).
  - This replaces Q8's ranking within each caliber. No caliber has the 20 round types needed to fill a top-5% band, so that ranking would leave the Legendary tier empty.
  - A pack takes the tier of the round inside it (Q62).
- **Ranking groups:** items are ranked against their own group. The groups are:
  - weapons
  - armour and helmets
  - rigs
  - backpacks
  - weapon mods
  - meds
  - provisions
  - barter items
  - keys
  - containers
  - ammo
  - other gear †
  - info, maps, special equipment, melee and throwables †

  The groups are Q4's list plus the last two †.
- **When ranking runs:** at server start, so items added by other mods are covered (Q4). A config list can override any item's rank (Q4).
- **Junk cut-off:** non-ammo items under 3,500 RUB leave the pool before ranking (Q41, Q51). Loose rounds and ammo packs are both exempt. Items you sell back are exempt (Q61).
- **Tiers:** each tier is a band of its group's ranking, computed after the junk cut-off (Q5, Q51).

  | Tier | Share of the group's items |
  |---|---|
  | Common | bottom 40% |
  | Uncommon | next 30% |
  | Rare | next 15% |
  | Epic | next 10% |
  | Legendary | top 5% |

- **Tier odds by rep (Q5, Q42):** these odds also drive Scav gear (Q44).

  | Rep | Common | Uncommon | Rare | Epic | Legendary |
  |---|---|---|---|---|---|
  | −7 | 80% | 15% | 4% | 1% | 0% |
  | 0 | 60% | 25% | 10% | 4% | 1% |
  | 3 (example) | 47.5% | 27.5% | 15% | 7% | 3% |
  | 6 | 35% | 30% | 20% | 10% | 5% |
  | 15 | 25% | 30% | 25% | 13% | 7% |

## Fence stock (A1–A9)

### Item pool (Q40, Q53)

**Kept out:**
- the global blacklist and the reward blacklist. This also keeps out Killa's armour and helmet and the Golden TT.
- quest items and items with no price;
- money, dogtags, secure containers, posters and radios;
- seasonal items outside their event;
- grenade and rocket launchers, the Unheard items and Sanitar's kit;
- 40 mm grenades and flare cartridges (Q64). The red flare is still a player Scav bonus item (Q44).
- loose guns. Guns are sold only as presets.

**Changed from vanilla:**
- **Limits dropped:**
  - Fence's own blacklist no longer applies. The only gun this lets in is the Mk-18, as a rare black-market gun (Q40).
  - The per-category price caps are dropped (Q40), and so is the penetration cap (Q8).
- **Food and drink:** sold, so provisions exist.
- **Headwear:** hats and caps are sold loose. Armour, helmets and armoured rigs stay presets, with plates.
- **Keys:** all keys and keycards are sold, including marked keys and Labs cards.
- **Presets:**
  - They include every default build plus SPT's 122 other weapon builds that pass the blacklists (57 guns). Those builds are Fence exclusives (Q53).
  - Random bot-style builds stay out (Q53).
  - Presets are checked against the same blacklists (Q40).

### Stock size and category mix (Q24, Q59, Q60)

| Rep | −7 | 0 | 6 | 15 |
|---|---|---|---|---|
| Offers | 25 | 50 | 100 | 150 |

- The separate rep-6 discount stock is dropped (Q24).
- Items you sell sit on top of these numbers (Q57).

| Category | Share |
|---|---|
| Weapon presets, including the Fence-exclusive builds | 9% |
| Armour, helmet and armoured-rig presets | 6% |
| Ammo, loose and in packs | 12% |
| Weapon mods, including magazines and scopes | 20% |
| Barter items | 15% |
| Meds, including stims | 10% |
| Provisions | 5% |
| Unarmoured rigs and backpacks | 6% |
| Other gear: headsets, eyewear, face covers, loose plates, armbands, hats | 7% |
| Keys and keycards | 5% |
| Containers (no secure containers) | 2% |
| Info items, maps, special equipment, melee, throwables | 3% |

- Each new offer rolls its category at random by these shares (Q60). The real mix drifts around the target.
- A category can cover more than one ranking group. For example, rigs and backpacks share a category, but each item keeps the tier from its own group †.

### Rolling one offer

```
RollOffer(rep):
    category = WeightedRandom(CategoryShares)                      // Q59, Q60
    // ammo: 1 offer in 4 is a pack, the rest loose rounds          // Q62
    tier     = WeightedRandom(TierOdds(rep))                       // Q5, Q42
    item     = UniformRandom(Pool[category][tier] - ItemsInStock)  // Q55: no duplicates
               // if that tier has nothing left: use the nearest tier that does †
    count    = Quantity(item, tier)                                // Q54, Q8
    if item is a preset and tier != Legendary:
        remove parts, chance = vanilla chance × StripFactor(rep)    // Q52
    condition = Condition(item, tier, rep)                          // Q6, Q40
    if item is a weapon, body armour or helmet
       and Chance(EnhanceChance[tier]):
        add one enhancement from the tier's range                   // Q25, Q33, Q43
    fir   = Chance(FirChance(category, rep))                        // Q22
    price = max(handbook × 1.3, flea × FleaMult), lowered for wear  // Q49 (presets: per part)
    if fir:                         price = price × 1.2             // Q22
    if Chance(DealChance(rep)):     price = price × (1 − DealDiscount())   // Q23
```

### Quantity (Q54, Q8)

- **Default:** 1 per offer.
- **Consumables** (meds, drugs, provisions, barter items): Common offers hold 1–3, Uncommon offers 1–2.
- **Ammo packs** are sold too (Q62):
  - one pack per offer, at the tier of the round inside;
  - about 25% of ammo offers are packs (config);
  - packs are 5–120 rounds, usually 20–30.
- **Loose rounds:** stack size shrinks with tier:

  | Tier | Rounds per offer |
  |---|---|
  | Common | 120–300 |
  | Uncommon | 95–240 † |
  | Rare | 70–180 † |
  | Epic | 45–120 † |
  | Legendary | 20–60 |

### Condition (Q6, Q52, Q40)

| Rep | Weapons (current / max) | Armour (current / max) | Meds, food, drink, keys, repair kits † (remaining) |
|---|---|---|---|
| 0 † | 70–100% / 95–100% | 75–100% / 92–100% | at least 50% |
| 6 | 85–100% / 98–100% | 85–100% / 98–100% | at least 75% |
| 15, or any Legendary item | 100% | 100% | 100% |

- **Missing parts on presets:**
  - Vanilla's per-slot removal chances are multiplied by a rep factor: ×1.25 at −7, ×1 at 0, ×0.5 at 6, ×0 at 15 (Q52).
  - Armour plates follow the same rule, with vanilla's two plate bugs fixed (Q52).
  - Legendary presets are always complete (Q52).

### Enhancements (A7: Q7, Q25, Q33, Q43)

- **What they are:** the repair-kit buffs from the game's Weapon Maintenance system (Q7).
  - Weapons get spread or malfunction-chance reduction.
  - Body armour and helmets get damage reduction (Q25).
- **One per item** (Q25).

| Tier | Chance | Strength |
|---|---|---|
| Common | 5% | SPT common range |
| Uncommon | 10% | SPT common range |
| Rare | 20% | SPT rare range |
| Epic | 35% | SPT rare range |
| Legendary | 60% | Legendary range: up to 30% spread, 35% malfunction, 25% damage reduction |

- **Ranges:**

  | | Spread | Malfunction | Damage reduction |
  |---|---|---|---|
  | SPT common | 1–10% | 4–6% | 2–10% |
  | SPT rare | 10–20% | 10–25% | 10–20% |

  The game has only two rarities, so Legendary enhancements show as Rare (Q43).
- **How long they last:** normal SPT rules (Q33).
  - The cut-off is 75–90% of the offer's durability when it's rolled, and the buff is lost below it.
  - Repairs don't remove it.
- **Price:** an enhancement doesn't change the offer's price †.

### FIR offers (A6: Q22)

| | Rep 0 † | Rep 6 | Rep 15 |
|---|---|---|---|
| Barter items, provisions, meds, keys †, info items and maps † | 5% | 20% | 35% |
| Equipment: weapons, armour, rigs, backpacks, mods, other gear †, containers †, ammo †, melee and throwables † | 0% | 3% | 10% |

FIR offers cost 20% more. Loose rounds are never FIR: the game never marks bought rounds as found in raid (B1). Ammo packs can be.

### Price and deals (A8: Q49, Q23)

- **Normal price:** the higher of handbook × 1.3 and flea × `FleaMult`, lowered for wear. `FleaMult` defaults to 1.0. Presets are priced part by part, counting only the parts that are left.
- **Deal chance:** 5% at rep 0 †, 12% at 6, 20% at 15.
- **Deal size:** 10–35% off. One deal in 20 is 50–60% off instead.
- **No price floor.** Reselling a deal for profit is allowed (Q23).
- **No other rep discount.** Rep changes prices only through deals.

### Refresh (Q13, Q45, Q58)

- **Interval:** every 15 min at −7, 10 at 0, 5 at 6 and 3 at 15. Vanilla's full regeneration every 4 minutes is replaced.

```
every RefreshInterval(rep):
    remove 20% of current offers at random, sold-back items included   // Q13, Q57
    while (offers not from sales) < StockSize(rep):
        add RollOffer(rep)                                             // bought-out slots refill here
```

- **Offers keep the rep they were rolled at.** A rep change shows up over the next few refreshes, not all at once (Q58).
- **Shrinking stock:** if the target size drops, refreshes add nothing until the stock fits (Q58).

### Items you sell to Fence (Q57, Q61)

- **Which sales count:** only sales on the trade screen add to the stock. The Scav "Sell all" button after a raid only pays money, as in vanilla.
- **Price:** handbook × 1.3 for every part, lowered for wear, as for rolled presets (B2). Attachments count, and so do the rounds in an ammo box. Sold-back items are never deals.
- **FIR status:** removed.
- **Stock rules:**
  - They don't count toward stock size or the duplicate rule.
  - Refreshes can remove them like any other offer, and nothing is rolled to replace them.
- **Junk:** everything you sell comes back, even items under the junk cut-off (Q61).

## Rep (B3, B7)

### Gains (Q10, Q17, Q18, Q31)

Target pace: 0.01–0.03 for a mediocre Scav raid, about 0.05 for a good one, and 0.10 or more for a great one (Q10).

| Source | Rep |
|---|---|
| Surviving | +0.01 |
| Helping Scavs or bosses, killing PMCs who attacked Scavs | vanilla, +0.01 to +0.05 each |
| Scav tasks | vanilla, +0.01 to +0.05 each |
| Killing any other PMC | +0.01 each (new). In practice every PMC counts, including those who attacked Scavs (B3) |
| Car extract | +0.05 the first time at each car extract, then 0.05 ÷ uses of that extract, minimum 0.01 (B4) |
| Co-op extract | +0.06, with the same shrinking rule |
| "Sell all" after a Scav raid | by what Fence pays: up to 100k 0, 100–200k +0.01, 200–400k +0.02, 400–800k +0.04, over 800k +0.05 |
| **Cap** | +0.15 per raid †: covers every gain above, including the car extract and "Sell all" |

- **Sales:** only "Sell all" on the post-raid Scav screen earns rep. Items moved to your stash and sold later don't (Q31).
- **Penalties:** kill penalties stay vanilla (Q10), plus the Q39 rule below. Penalties are never capped.

### Keeping high rep hard to hold (Q2, Q16, Q39)

- **Diminishing gains:** every gain is multiplied by ×1 up to rep 6, ×0.5 at 10 and ×0.25 at 15, linear in between. This also applies to sales rep (Q31). The cap is applied after this †.
- **Kill penalties at every level from 6 up (Q39):** vanilla applies these only at the top level. They now use your current whole level as the floor, which needs a client patch.
  - **Unprovoked Scav kill:** the normal penalty, plus you lose everything above your current whole level.
  - **Friendly boss kill:** you drop to just below your current whole level.
- **No decay** (Q16) and **no quota** (Q30).

### Fence levels 7–15 (Q36, Q45)

Levels 7–15 are copied from level 6, then these values scale linearly from 6 to 15:

| Effect | −7 | 0 | 6 | 15 |
|---|---|---|---|---|
| Scav exits offered | 1 | 3 | 6 | 8 |
| What Fence pays for your items | −17% | ±0 | +25% | +43% |
| Scav Case time | ×9 | ×1 | ×0.5 | ×0.3 |
| Car extract price | ×4 | ×1 | ×0.3 | ×0.1 |
| Other paid exits (`PaidExitCostModifier`) | ×4 | ×1 | ×0.5 | ×0.25 |
| BTR delivery space | 1×1 | 5×2 | 7×4 | 8×6 |
| Transit space | 1×1 | 3×4 | 5×5 | 6×6 |
| Scav cooldown (Q38) | ×6 | ×1 | ×0.4 | ×0.25 |

- Exit counts and grid sizes round to whole numbers at each level.
- Effects already at their best at 6 stay there: AI Scav help chances, friendly bosses, Scav backup and BTR access. BTR service prices stay at their level-6 values.
- The −7, 0 and 6 columns are vanilla.

### Seeing rep (Q20, Q32)

- **In raid:** the client shows a short message each time rep changes, for example "Fence −0.05: killed a Scav", with a running total for the raid. There's no permanent on-screen element.
- **After the raid:** the client corrects the Fence standing section on the Statistics page to show values after Re-Fenced's rules.
- **"Sell all":** pressing it shows the sales rep, for example "Fence +0.02 for 312,000 roubles".

### Milestones (B7: Q28, Q46, Q47, Q48)

| Level | Milestone |
|---|---|
| −7 to −6 | AI Scavs are hostile, and the BTR refuses service. The messages are tied to −5: reaching it ends this, dropping below it starts it |
| 0 | A player Scav matches an AI Scav |
| 4 | Scav Labs without a keycard |
| 6 | Friendly bosses and Scav backup; the Q39 rules begin |

- Above 6, everything keeps scaling, but nothing new switches on (Q46).
- **Messages:**
  - Fence messages you the first time you ever reach each whole level.
  - The first time you ever drop below a whole level, a message says what you lost.
  - After that, crossing that level is silent.
- **Existing profiles:** when the mod first sees a profile, every level at or below its current rep counts as already reached.
- **README:** holds the full milestone table. An in-game panel can come later.

## Player Scav (B1, B2, B4, B5, B6)

### Gear (B1: Q9, Q44)

Each new Scav is built from the AI Scav template, then adjusted by your exact rep in five steps:

1. **More slots filled:** gear slots and weapon attachment slots are filled more often.
2. **More items:** the average number of meds, stims, spare magazines, grenades and loot items rises.
3. **Better items:**
   - Every possible item, whether gear, ammo or loot, is weighted by how much likelier its tier is at your rep than at rep 0.
   - So `weight × odds[tier] / odds0[tier]`, where `odds0` is the tier odds at rep 0. At rep 0 the Scav is exactly an AI Scav.
4. **PMC gear:** above rep 0, part of each slot's weight goes to items from the PMC gear lists, picked by the step 3 tier odds.
   - A PMC weapon comes with PMC attachments and ammo.
   - Anything kept out of Re-Fenced's pool is never added.
5. **Bonus items:** the chances of a Labs access card, a red flare and the rusted bloody key rise with rep.

SPT's normal bot generator then builds the Scav, still without a secure container. The per-level settings in `playerscav.json` stop being used.

| | −7 | 0 (AI Scav) | 3 | 6 (vanilla rep 6) | 15 |
|---|---|---|---|---|---|
| Body armour | 3% | 18% | 53% | 88% | 100% |
| Helmet | 50% | 70% | 83% | 96% | 100% |
| Backpack | 34% | 64% | 82% | 100% | 100% |
| Pistol | 0% | 8% | 41% | 73% | 90% |
| Weapon attachment slots | 20 points below AI Scav | AI Scav | half the rep-6 bonus | vanilla rep-6 bonus | 1.3 × that bonus, max 100% |
| Healing items (average) | 0.3 | 0.7 | 1.7 | 2.7 | 4 |
| Stims (average) | 0 | 0.1 | 1.4 | 2.7 | 4 |
| Spare magazines (average) | 1 | 1.9 | 2.9 | 3.8 | 4.5 |
| Grenades (average) | 0 | 0.6 | 2.2 | 3.7 | 4 |
| Loot items (average) | 2 | 5 | 6.5 | 8 | 12 |
| Share of picks from PMC lists | 0% | 0% | 12.5% | 25% | 50% |
| Labs access card / red flare | 0% | 0% | 13.5% / 11.5% | 27% / 23% | 40% / 35% |

Painkillers follow the healing-item row.

### Labs (B4: Q11)

- Scavs can pick Labs from rep 4. The server opens the map to them per player.
- No keycard is needed. The game already skips that check for Scavs.
- Labs uses the normal Scav cooldown and has no other cost.
- Labs has three Scav exits, and your Fence level decides how many you get.

### Reroll (B5: Q27)

- **Where:** a "Reroll Scav" button on the Scav screen, added by the client part. It gives you a new Scav straight away.
- **Confirming:** the first click shows the price; a second click within 4 seconds pays (B5).
- **Price:** the first reroll before a raid costs 50,000 RUB at rep 0 †, 25,000 at 6 and 10,000 at 15. Each further reroll before the same raid costs double. The count resets after your next Scav raid; a PMC raid doesn't use the Scav, so it doesn't reset it (B5).
- **Cooldown:** there's a fixed 10-minute wait between rerolls.
- **Scav cooldown:** a reroll doesn't start a new one and doesn't skip one that's running.

### Cooldown (B6: Q12, Q29, Q38)

- **Formula:** the 25-minute base times the Fence level's modifier.
- **Up to 6:** vanilla's modifiers, ×6 at −7, ×1 at 0, ×0.7 at 3 and ×0.4 at 6.
- **Above 6:** the modifier falls linearly by whole level to ×0.25 at 15 (Q38).
- **Intelligence Center:** its discount is unchanged.

### Reason to run Scavs (B2: Q50)

- **Covered by:**
  - better gear (Q44)
  - Labs from rep 4 (Q11)
  - more exits and cheaper car extracts (Q45)
  - rerolls (Q27)
  - a shorter cooldown (Q38)
- **Ephemeral keys:** revisit after playtesting.

## Unchanged from vanilla

- **Co-op extract gift:** 2–5 barter items (Q56). Co-op extracts are rare in SPT anyway.
- **Kill penalties:** the amounts are unchanged (Q10). Only the level rule changes (Q39).

## Dropped or deferred

- **Rejected:** offers picked from what you need, such as hideout items or ammo for your guns (Q21).
- **Tabled until after playtesting:**
  - ephemeral keys for Scavs (Q26, Q50)
  - one-off unlocks above 6 (Q46)
- **Dropped:** a sales quota (Q30).
- **Skipped for now:**
  - gear bias and focus on reroll (B8, Q35)
  - the hideout tie-in (Q37)
- **Later, if needed:** enhancements that change other stats through the client part (Q7c).

## Filled-in defaults (†), confirmed

| # | Gap | Default |
|---|---|---|
| 1 | No −7 value was set for durability (Q6), FIR chance (Q22), deal chance (Q23) or reroll price (Q27). | Below rep 0 these keep their rep-0 values. Negative rep is already worse through tier odds, stock size, missing parts and refresh time. |
| 2 | Q8 said "loose rounds only, as now", but vanilla Fence also sells ammo packs. | Changed by the author: ammo packs are sold. The details are in Q62. |
| 3 | The scope of the +0.15 cap per raid (Q17). | It covers every gain from one Scav raid, including the car extract and "Sell all". Diminishing gains apply first, and penalties are never capped. |
| 4 | Whether an enhancement raises the price. | It doesn't. Finding one is part of the treasure hunt. |
| 5 | FIR chance (Q22) for the categories it didn't name. | Keys, info items and maps use the barter row. Other gear, containers, ammo, melee and throwables use the equipment row. |
| 6 | Repair kits' remaining uses. | They follow the meds column (Q6), as keys do (Q40). |
| 7 | A rolled tier has nothing left in its category. | Use the nearest tier that has something. |
| 8 | Ammo stack sizes for the middle tiers (Q8). | Spaced evenly: 95–240, 70–180 and 45–120. |
| 9 | Q4's ranking groups don't match Q59's categories. | Rank within Q4's groups plus "other gear" and "info, maps, special equipment, melee, throwables". A category takes each item's tier from its own group. |

## Decided while building

| # | Question | Decision |
|---|---|---|
| B1 | Can loose rounds be FIR offers? | No. The game never marks bought rounds as found in raid, whatever the trader sends. Ammo packs can be. |
| B2 | What a sold-back item costs. | Every part is priced, as for rolled presets, so a gun sold with attachments costs what its parts are worth. Q57's "handbook × 1.3 lowered for wear" applies per part. |
| B3 | Which PMC kills earn +0.01. | Every PMC killed as a Scav. The raid results don't say which PMCs attacked Scavs, so those earn the vanilla reward and the +0.01. |
| B4 | What "uses" means for the shrinking extract gain. | Uses of that extract, as vanilla counts them, not of the map. |
| B5 | Reroll details the spec left open. | A second click confirms the price. The doubling resets after the next Scav raid. |
| B6 | In-raid messages vs the final figure. | The messages show the raw in-raid changes. The gain multiplier and the cap apply at raid end; the Statistics page shows the result and the standing after the raid. |
