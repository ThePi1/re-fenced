# Re-Fenced design

This is the spec for Re-Fenced. The rules were settled in a Q&A (Q1-Q64) and confirmed on 2026-12-16. Everything here is built as of 0.1.0.

Each heading lists the original spec items (A, B, C, explained in the appendix) and the questions (Qn) behind it. A few gaps were filled in after the Q&A, and some details were decided while building. Both are listed at the end.

## Conventions (Q36, Q42, Q44, Q45)

- Rep means Fence standing, which is also Scav rep. It runs from -7 to 15, and nothing stops scaling at 6.
- Most numbers are given at rep -7, 0, 6 and 15. In between they scale linearly with your exact rep, so 3.42 counts as 3.42. The exception is values stored on Fence's loyalty levels, which change at whole levels.
- Every number is a config default.
- FIR means found in raid.

## Goals (Q3, Q21, Q34)

- Fence's stock should be worth checking. It starts as a treasure hunt and gets more reliable as rep rises, ending up half black market, half treasure hunt.
- Fence is the place for hard-to-find gear, but he doesn't pick items based on what you need.
- Player Scav runs should be more interesting and worth doing.

## Architecture (Q1, Q14a, Q14b, Q14c, Q15, Q48)

- The mod is one download with two parts.
  - The server part works on its own. It handles Fence's stock, Scav gear and the rep rules.
  - The client part adds the reroll button, in-raid rep messages, the corrected post-raid breakdown and the kill penalty change. Every Fika player installs it.
- Each player has their own Fence stock. Items you sell only go into your own stock, the stock survives server restarts, and Fence's offers stay off the flea market.
- One small file per profile holds that player's stock and milestone flags.

## Item ranking and tiers (C1; Q4, Q5, Q8, Q41, Q42, Q44, Q51, Q61, Q62, Q63)

- Items are scored by flea price, or by handbook price if they have no flea price.
- Ammo is scored by penetration, across all calibers. Q8 ranked ammo within each caliber, but no caliber has the 20 round types needed to fill a top-5% band, so the Legendary tier would have been empty. An ammo pack takes the tier of the round inside it.
- Items are ranked against their own group:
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
  - other gear
  - info, maps, special equipment, melee and throwables

  The last two were added to Q4's list (gap 9).
- Ranking runs at server start, so items added by other mods are included. A config list can override any item's tier.
- Non-ammo items under 3,500 RUB are dropped as junk before ranking. Loose rounds, ammo packs and items you sell back are exempt.
- Each tier is a band of its group's ranking, taken after the junk cut-off:

  | Tier | Share of the group |
  |---|---|
  | Common | bottom 40% |
  | Uncommon | next 30% |
  | Rare | next 15% |
  | Epic | next 10% |
  | Legendary | top 5% |

- Tier odds by rep. The same odds also drive Scav gear.

  | Rep | Common | Uncommon | Rare | Epic | Legendary |
  |---|---|---|---|---|---|
  | -7 | 80% | 15% | 4% | 1% | 0% |
  | 0 | 60% | 25% | 10% | 4% | 1% |
  | 3 (example) | 47.5% | 27.5% | 15% | 7% | 3% |
  | 6 | 35% | 30% | 20% | 10% | 5% |
  | 15 | 25% | 30% | 25% | 13% | 7% |

## Fence stock (A1-A9)

### Item pool (Q8, Q40, Q53, Q64)

Kept out:

- the global and reward blacklists, which also keep out Killa's armour and helmet and the Golden TT
- quest items and items with no price
- money, dogtags, secure containers, posters and radios
- seasonal items outside their event
- grenade and rocket launchers, the Unheard items and Sanitar's kit
- 40 mm grenades and flare cartridges. The red flare is still a player Scav bonus item.
- loose guns. Guns are only sold as presets.

Changed from vanilla:

- Fence's own blacklist no longer applies. The only gun this lets in is the Mk-18, as a rare black-market gun.
- The per-category price caps and the penetration cap are gone.
- Food and drink are sold, so the provisions category has items.
- Hats and caps are sold loose. Armour, helmets and armoured rigs stay presets, with plates.
- All keys and keycards are sold, including marked keys and Labs cards.
- Presets include every default build plus SPT's 122 other weapon builds that pass the blacklists (57 guns). Only Fence sells those builds. Random bot-style builds stay out, and presets are checked against the same blacklists.

### Stock size and category mix (Q24, Q57, Q59, Q60)

| Rep | -7 | 0 | 6 | 15 |
|---|---|---|---|---|
| Offers | 25 | 50 | 100 | 150 |

- The separate rep-6 discount stock is gone.
- Items you sell are on top of these numbers.

| Category | Share |
|---|---|
| Weapon presets, including the Fence-only builds | 9% |
| Armour, helmet and armoured rig presets | 6% |
| Ammo, loose and in packs | 12% |
| Weapon mods, including magazines and scopes | 20% |
| Barter items | 15% |
| Meds, including stims | 10% |
| Provisions | 5% |
| Unarmoured rigs and backpacks | 6% |
| Other gear: headsets, eyewear, face covers, loose plates, armbands, hats | 7% |
| Keys and keycards | 5% |
| Containers (no secure containers) | 0.1% (D9) |
| Info items, maps, special equipment, melee, throwables | 3% |

- Each new offer picks its category at random using these shares, so the real mix drifts around them.
- The shares are weights: a category's chance is its share divided by the total. They add up to 98.1, so the other categories come out slightly above the figures shown.
- A category can span more than one ranking group. Rigs and backpacks share a category, for example, but each item keeps the tier from its own group.

### Rolling one offer (Q55)

```
RollOffer(rep):
    category = WeightedRandom(CategoryShares)
    // for ammo, 1 offer in 4 is a pack and the rest are loose rounds
    tier     = WeightedRandom(TierOdds(rep))
    item     = UniformRandom(Pool[category][tier] - ItemsInStock)   // no duplicates
               // if that tier is empty, use the nearest tier that isn't
    count    = Quantity(item, tier)
    if item is a preset and tier != Legendary:
        remove parts, chance = vanilla chance * StripFactor(rep)
    condition = Condition(item, tier, rep)
    if item is a weapon, body armour or helmet and Chance(EnhanceChance[tier]):
        add one enhancement from the tier's range
    fir   = Chance(FirChance(category, rep))
    price = max(handbook * 1.3, flea * FleaMult), lowered for wear   // presets: per part
    if fir:                     price = price * 1.2
    if Chance(DealChance(rep)): price = price * (1 - DealDiscount())
```

### Quantity (Q8, Q54, Q62)

- One per offer by default.
- Consumables (meds, drugs, provisions, barter items): Common offers have 1-3, Uncommon offers 1-2.
- Ammo packs are sold too, one per offer, at the tier of the round inside. About 25% of ammo offers are packs. Packs hold 5-120 rounds, usually 20-30.
- Stacks of loose rounds get smaller at higher tiers:

  | Tier | Rounds per offer |
  |---|---|
  | Common | 120-300 |
  | Uncommon | 95-240 |
  | Rare | 70-180 |
  | Epic | 45-120 |
  | Legendary | 20-60 |

### Condition (Q6, Q40, Q52)

| Rep | Weapons (current / max) | Armour (current / max) | Meds, food, drink, keys, repair kits (remaining) |
|---|---|---|---|
| 0 | 70-100% / 95-100% | 75-100% / 92-100% | at least 50% |
| 6 | 85-100% / 98-100% | 85-100% / 98-100% | at least 75% |
| 15, or any Legendary item | 100% | 100% | 100% |

Missing parts on presets:

- Vanilla's chance of removing each part is multiplied by 1.25 at rep -7, 1 at 0, 0.5 at 6 and 0 at 15.
- Armour plates follow the same rule, with vanilla's two plate bugs fixed.
- Legendary presets are always complete.

### Enhancements (A7; Q7, Q25, Q33, Q43)

Enhancements are the repair-kit buffs from the game's weapon maintenance system. Weapons get less spread or a lower malfunction chance, and body armour and helmets get damage reduction. An item gets at most one.

| Tier | Chance | Strength |
|---|---|---|
| Common | 5% | SPT common range |
| Uncommon | 10% | SPT common range |
| Rare | 20% | SPT rare range |
| Epic | 35% | SPT rare range |
| Legendary | 60% | Legendary range: up to 30% spread, 35% malfunction, 25% damage reduction |

| Range | Spread | Malfunction | Damage reduction |
|---|---|---|---|
| SPT common | 1-10% | 4-6% | 2-10% |
| SPT rare | 10-20% | 10-25% | 10-20% |

- The game only has two rarities, so Legendary enhancements show as Rare.
- They last as normal in SPT. The buff is lost below a cut-off of 75-90% of the durability the offer was rolled with, and repairs don't remove it.
- An enhancement doesn't change the price.

### FIR offers (A6; Q22)

| | Rep 0 | Rep 6 | Rep 15 |
|---|---|---|---|
| Barter items, provisions, meds, keys, info items and maps | 5% | 20% | 35% |
| Equipment: weapons, armour, rigs, backpacks, mods, other gear, containers, ammo, melee and throwables | 0% | 3% | 10% |

FIR offers cost 20% more. Loose rounds are never FIR, because the game never marks bought rounds as found in raid (D1). Ammo packs can be.

### Price and deals (A8; Q23, Q49)

- The normal price is the higher of 1.3 times the handbook price and the flea price times `FleaMult` (default 1.0), lowered for wear. Presets are priced part by part, counting only the parts that are left.
- Deal chance: 5% at rep 0, 12% at 6, 20% at 15.
- A deal is 10-35% off. One deal in 20 is 50-60% off instead.
- There's no price floor, so reselling a deal for profit is allowed.
- Rep only changes prices through deals. There's no other rep discount.

### Restocks (Q13, Q45, Q57, Q58)

Fence restocks every 15 minutes at rep -7, 10 at 0, 5 at 6 and 3 at 15. This replaces vanilla's full regeneration every 4 minutes.

```
every RestockInterval(rep):
    remove 20% of current offers at random, sold-back items included
    while (offers not from sales) < StockSize(rep):
        add RollOffer(rep)     // bought-out slots refill here
```

- Offers keep the rep they were rolled at, so a rep change shows up over the next few restocks rather than all at once.
- If the target size drops, restocks add nothing until the stock fits.
- If you've been away, up to 10 missed restocks run the next time you open Fence (D7).

### Items you sell to Fence (Q57, Q61)

- Only sales on the trade screen add to the stock. "Sell all" after a Scav raid only pays money, as in vanilla.
- The price is 1.3 times the handbook price of every part, lowered for wear, as for rolled presets (D2). Attachments count, and so do the rounds in an ammo box. Sold-back items are never deals.
- They lose FIR status.
- They don't count toward stock size or the no-duplicates rule. Restocks can remove them like any other offer, and nothing is rolled to replace them.
- Everything you sell comes back, even items under the junk cut-off.

## Rep (B3, B7)

### Gains (Q10, Q17, Q18, Q31)

The target pace is 0.01-0.03 for a mediocre Scav raid, about 0.05 for a good one, and 0.10 or more for a great one.

| Source | Rep |
|---|---|
| Surviving | +0.01 |
| Helping Scavs or bosses, killing PMCs who attacked Scavs | vanilla, +0.01 to +0.05 each |
| Scav tasks | vanilla, +0.01 to +0.05 each |
| Killing any other PMC | +0.01 each (new). In practice every PMC counts, including ones who attacked Scavs (D3) |
| Car extract | +0.05 the first time at each car extract, then 0.05 divided by how many times you've used that extract, at least 0.01 (D4) |
| Co-op extract | +0.06, shrinking the same way |
| "Sell all" after a Scav raid | by what Fence pays: nothing up to 100k, +0.01 for 100-200k, +0.02 for 200-400k, +0.04 for 400-800k, +0.05 over 800k |
| Cap | +0.15 per raid. It covers every gain above, including the car extract and "Sell all" |

- Only "Sell all" on the post-raid Scav screen earns sales rep. Items moved to your stash and sold later don't.
- Kill penalties are as in vanilla, plus the level rule below. Penalties are never capped.

### Keeping high rep hard to hold (Q2, Q16, Q30, Q39)

- Every gain is multiplied by 1 up to rep 6, 0.5 at 10 and 0.25 at 15, linear in between. This includes sales rep. The cap applies after this.
- Kill penalties apply at every level from 6 up, using your current whole level as the floor. Vanilla only does this at the top level. This needs the client part.
  - Unprovoked Scav kill: the normal penalty, plus you lose everything above your current whole level.
  - Friendly boss kill: you drop to just below your current whole level.
- Rep doesn't decay, and there's no quota.

### Fence levels 7-15 (Q36, Q38, Q45)

Levels 7-15 are copies of level 6, with these values scaling linearly from 6 to 15:

| Effect | -7 | 0 | 6 | 15 |
|---|---|---|---|---|
| Scav exits offered | 1 | 3 | 6 | 8 |
| What Fence pays for your items | -17% | 0% | +25% | +43% |
| Scav Case time | 9x | 1x | 0.5x | 0.3x |
| Car extract price | 4x | 1x | 0.3x | 0.1x |
| Other paid exits (`PaidExitCostModifier`) | 4x | 1x | 0.5x | 0.25x |
| BTR delivery space | 1x1 | 5x2 | 7x4 | 8x6 |
| Transit space | 1x1 | 3x4 | 5x5 | 6x6 |
| Scav cooldown | 6x | 1x | 0.4x | 0.25x |

- Exit counts and grid sizes round to whole numbers at each level.
- Effects already at their best at 6 stay there: AI Scav help chances, friendly bosses, Scav backup and BTR access. BTR service prices stay at their level-6 values.
- The -7, 0 and 6 columns are vanilla.

### Seeing rep (Q20, Q32)

- In raid, the client shows a short message each time rep changes, for example "Fence -0.05: killed a Scav", with a running total for the raid. Nothing stays on screen.
- After the raid, the client corrects the Fence standing section of the Statistics page to show the values after Re-Fenced's rules (D6).
- "Sell all" comes on the screen before the Statistics page, so its rep is shown there as a "Sold to Fence" line, included in the overall change and the standing (D8).

### Milestones (B7; Q28, Q46, Q47, Q48)

| Level | Milestone |
|---|---|
| -7 to -6 | AI Scavs are hostile and the BTR refuses service. The messages are tied to -5: reaching it ends this, dropping below it starts it. |
| 0 | A player Scav matches an AI Scav |
| 4 | Scavs can go into Labs without a keycard |
| 6 | Friendly bosses and Scav backup, and the level-floor kill penalties start |

- Above 6 everything keeps scaling, but nothing new switches on.
- Fence messages you the first time you ever reach each whole level. The first time you ever drop below a whole level, a message says what you lost. After that, crossing that level is silent.
- When the mod first sees an existing profile, every level at or below its current rep counts as already reached.
- The README has the full milestone table. An in-game panel could come later.

## Player Scav (B1, B2, B4, B5, B6)

### Gear (B1; Q9, Q44)

Each new Scav starts from the AI Scav template and is then adjusted by your exact rep in five steps:

1. Gear slots and weapon attachment slots are filled more often.
2. The average number of meds, stims, spare magazines, grenades and loot items goes up.
3. Better items: every possible item (gear, ammo or loot) is weighted by how much likelier its tier is at your rep than at rep 0, so `weight * odds[tier] / odds0[tier]`, where `odds0` is the tier odds at rep 0. At rep 0 the Scav is exactly an AI Scav.
4. PMC gear: above rep 0, part of each slot's weight goes to items from the PMC gear lists, picked with the step 3 odds. A PMC weapon comes with PMC attachments and ammo. Anything kept out of Re-Fenced's item pool is never added.
5. Bonus items: the chances of a Labs access card, a red flare and the rusted bloody key go up with rep.

SPT's normal bot generator then builds the Scav, still without a secure container. The per-level settings in `playerscav.json` are no longer used.

| | -7 | 0 (AI Scav) | 3 | 6 (vanilla rep 6) | 15 |
|---|---|---|---|---|---|
| Body armour | 3% | 18% | 53% | 88% | 100% |
| Helmet | 50% | 70% | 83% | 96% | 100% |
| Backpack | 34% | 64% | 82% | 100% | 100% |
| Pistol | 0% | 8% | 41% | 73% | 90% |
| Weapon attachment slots | 20 points below AI Scav | AI Scav | half the rep-6 bonus | vanilla rep-6 bonus | 1.3 times that bonus, max 100% |
| Healing items (average) | 0.3 | 0.7 | 1.7 | 2.7 | 4 |
| Stims (average) | 0 | 0.1 | 1.4 | 2.7 | 4 |
| Spare magazines (average) | 1 | 1.9 | 2.9 | 3.8 | 4.5 |
| Grenades (average) | 0 | 0.6 | 2.2 | 3.7 | 4 |
| Loot items (average) | 2 | 5 | 6.5 | 8 | 12 |
| Share of picks from PMC lists | 0% | 0% | 12.5% | 25% | 50% |
| Labs access card / red flare | 0% | 0% | 13.5% / 11.5% | 27% / 23% | 40% / 35% |

Painkillers follow the healing items row.

### Labs (B4; Q11)

- Scavs can pick Labs from rep 4. The server opens the map to them per player.
- No keycard is needed, since the game already skips that check for Scavs.
- Labs uses the normal Scav cooldown and costs nothing else.
- Labs has three Scav exits, and your Fence level decides how many you get. This hasn't been checked in game yet.

### Reroll (B5; Q27)

- A "Reroll Scav" button on the Scav screen, added by the client part, gives you a new Scav straight away. The first click shows the price, and a second click within 4 seconds pays (D5).
- The first reroll before a raid costs 50,000 RUB at rep 0, 25,000 at 6 and 10,000 at 15. Each further reroll before the same raid costs double. The count resets after your next Scav raid. A PMC raid doesn't use the Scav, so it doesn't reset the count (D5).
- There's a fixed 10-minute wait between rerolls.
- A reroll doesn't start a new Scav cooldown or skip one that's running.

### Cooldown (B6; Q12, Q29, Q38)

- The Scav cooldown is the 25-minute base times the Fence level's modifier.
- Up to level 6 the modifiers are vanilla: 6x at -7, 1x at 0, 0.7x at 3 and 0.4x at 6.
- Above 6 the modifier drops by whole level, linearly, to 0.25x at 15.
- The Intelligence Center discount is unchanged.

### Reasons to run Scavs (B2; Q11, Q27, Q38, Q44, Q45, Q50)

Better gear, Labs from rep 4, more exits and cheaper car extracts, rerolls, and a shorter cooldown. Ephemeral keys get another look after playtesting.

## Unchanged from vanilla (Q10, Q39, Q56)

- The co-op extract gift is still 2-5 barter items. Co-op extracts are rare in SPT anyway.
- Kill penalty amounts are unchanged. Only the level rule changes.

## Dropped or deferred

- Rejected: picking offers based on what you need, such as hideout items or ammo for your guns (Q21).
- Waiting for playtesting: ephemeral keys for Scavs (Q26, Q50) and one-off unlocks above 6 (Q46).
- Dropped: a sales quota (Q30).
- Skipped for now: gear bias and focus on reroll (B8, Q35), and the hideout tie-in (Q37).
- Maybe later: enhancements that change other stats, through the client part (Q7c).

## Gaps filled in after the Q&A

| # | Gap | Default |
|---|---|---|
| 1 | No -7 value was set for durability (Q6), FIR chance (Q22), deal chance (Q23) or reroll price (Q27). | Below rep 0 these keep their rep-0 values. Negative rep is already worse through tier odds, stock size, missing parts and restock time. |
| 2 | Q8 said "loose rounds only, as now", but vanilla Fence also sells ammo packs. | Changed by the author: ammo packs are sold (Q62). |
| 3 | What the +0.15 cap per raid covers (Q17). | Every gain from one Scav raid, including the car extract and "Sell all". Diminishing gains apply first, and penalties are never capped. |
| 4 | Whether an enhancement raises the price. | It doesn't. Finding one is part of the treasure hunt. |
| 5 | FIR chance (Q22) for the categories it didn't name. | Keys, info items and maps use the barter row. Other gear, containers, ammo, melee and throwables use the equipment row. |
| 6 | Repair kits' remaining uses. | They follow the meds column (Q6), like keys (Q40). |
| 7 | A rolled tier has nothing left in its category. | Use the nearest tier that has something. |
| 8 | Ammo stack sizes for the middle tiers (Q8). | Spaced evenly: 95-240, 70-180 and 45-120. |
| 9 | Q4's ranking groups don't match Q59's categories. | Rank within Q4's groups plus "other gear" and "info, maps, special equipment, melee, throwables". A category takes each item's tier from its own group. |

## Decided while building

| # | Question | Decision |
|---|---|---|
| D1 | Can loose rounds be FIR offers? | No. The game never marks bought rounds as found in raid, whatever the trader sends. Ammo packs can be. |
| D2 | What does a sold-back item cost? | Every part is priced, as for rolled presets, so a gun sold with attachments costs what its parts are worth. Q57's "1.3 times handbook, lowered for wear" applies per part. |
| D3 | Which PMC kills earn +0.01? | Every PMC killed as a Scav. The raid results don't say which PMCs attacked Scavs, so those earn the vanilla reward and the +0.01. |
| D4 | What counts as a use for the shrinking extract gain? | Uses of that extract, as vanilla counts them, not of the map. |
| D5 | Reroll details the spec left open. | A second click confirms the price. The doubling resets after the next Scav raid. |
| D6 | In-raid messages vs the final figure. | The messages show the raw in-raid changes. The gain multiplier and the cap apply at raid end, and the Statistics page shows the result and the standing after the raid. |
| D7 | What happens to restocks while you're away? | Up to 10 missed restocks run the next time you open Fence. |
| D8 | Where does the rep from "Sell all" show? | On the Statistics page, which comes right after the "Sell all" screen, not as a message of its own. A sale only counts there if it was made after the raid ended. |
| D9 | How common should cases be? | 0.1% of new offers, down from Q59's 2%. At 2% they felt too common in play: one stock of 147 offers had 6. |

## Appendix: spec items

The original spec listed these items. Each heading above names the ones it covers. D1-D9 are explained in "Decided while building" above.

| Item | What it asked for |
|---|---|
| A1 | Give each player their own Fence stock. |
| A2 | Make the quality and size of Fence's stock scale with rep. |
| A3 | Cut down the junk in Fence's stock. |
| A4 | Make items less worn, and less worn still at higher rep. |
| A5 | Offer a broader range of items, with rarity on an ARPG-style curve. |
| A6 | Sell some found-in-raid items, more often at higher rep and more often for barter items than for gear. |
| A7 | Sell some items with "enchants", more and better ones on rarer items. |
| A8 | Let prices move away from an item's usual value, with deals that come more often at higher rep. |
| A9 | Rework how Fence sells ammo. |
| B1 | Make player Scav gear scale smoothly with rep instead of in fixed steps. |
| B2 | Give Scav runs a reason to compete with high-investment PMC runs. |
| B3 | Rebalance how rep is gained, and add new ways to gain it. |
| B4 | Let player Scavs go into Labs without a keycard at high rep. |
| B5 | Let you reset your player Scav from the main menu without dying in a raid first. |
| B6 | Check whether the Scav cooldown is the right length. |
| B7 | Add Scav progression beyond rep 0 to 6. |
| B8 | Let you customize or bias your Scav's gear. |
| C1 | Rank items into tiers, possibly in a different way for each kind of gear. |
