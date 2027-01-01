# Hephaestus Technique

Hephaestus Technique 0.10.11 targets Vintage Story 1.23.0-rc.1. Use 0.10.10 for 1.22. It requires Lost Relics 1.7.1 or newer. Stability Spikes is optional and supplies the two beacon pommels.

## Learn and file a manual

Manuals can drop from ruined lore bookshelves. Read the manual, then right-click a Master Smith Reference while holding it to file it. Sneak and use the shelf with an empty hand to retrieve the latest manual. Craft the reference from eight cobblestone slabs around charcoal. For anvil techniques, the reference must be within eight blocks of the empty anvil.

| Manual | Technique |
| --- | --- |
| Curved Blades Manual | Hold a steel falx and keep a steel ingot at 800 °C or hotter in your hotbar. Sneak and use the anvil to make a steel scimitar. A scimitar does 5.75 damage (6.275 in titanium), 0.5 more than a steel falx or sabre. |
| Otherworldly Smithing | Hold a steel falx or scimitar and keep a hot iridium or titanium ingot in your hotbar. Sneak and use the anvil to reforge the blade. Scimitars also require Curved Blades. The ingots come from the game or a compatible metal mod. |
| Book of Blocking | Chisel an iron or steel plate into four strips. Hold a crude shield and keep four matching strips in your hotbar. Sneak and use the anvil to make a tower shield. |
| Minerologist Refinement Book | Needs RetroTale for its Dirty Slime. Use Dirty Slime, without sneaking, on iron or steel at 900 °C or hotter, either on the anvil or in an ingot mold. Forge that metal into a pickaxe head and craft the pickaxe. Whenever it breaks stone or ore, every ore within 12 blocks shows through the rock for 2 seconds. Other tools forged from the metal gain nothing. |
| Book of Spears | Hold a metal spear and keep a spearhead of the same metal in your hotbar, hot enough to work. Sneak and use the anvil to weld it on. The spear becomes a Biprong with 1.5× its damage. Repeat with the Biprong for a Trident with 2× the damage of the original spear. The bonus counts in the hand and thrown. |
| Great Sword Manual | Hold a metal falx and keep a hot plate of the same metal in your hotbar. Sneak and use the anvil to forge a Great Sword. See [Great Sword](#great-sword). |
| Great Axe Manual | Hold a metal axe and keep two hot plates of the same metal in your hotbar. Sneak and use the anvil to forge a Great Axe. See [Great Axe](#great-axe). |
| Titan Smithing | Lets you work titanium on a steel anvil, once it is 834 °C or hotter. See [Titanium](#titanium). Titanium Biprongs and Tridents need this book too. |
| Pommel Technique Book | File it within eight blocks of the Finishing Table. Put a sword in the blade bed and a Stable or Unstable Beacon in the pommel tray, then use a hammer on the table. The sword carries the held beacon effect. |

## Great Sword

It needs both hands: with anything in the off hand it cannot strike. It reaches 3 blocks and lasts as long as the falx it was made from (2656 in titanium).

| Metal | Damage |
| --- | --- |
| Copper | 4.25 |
| Bismuth, tin, black bronze | 4.75, 5, 5.25 |
| Iron, meteoric iron, steel | 5.5, 5.75, 5.75 |
| Titanium | 11.5 |

A Stable or Unstable Beacon on the pommel makes it a Stable or Unstable Great Sword. It carries the beacon's held effect. A Stable one deals triple damage to rust creatures, an Unstable one to Valkoyev, Archvalkoyev and Tungster. Titanium ones deal double instead.

## Great Axe

A massive axe for both hands, made for fighting only: it fells no trees. It hits harder than the Great Sword and swings slower, 1.2 seconds a blow against 0.77, so both deal about the same over time. It reaches 3 blocks and rests over the shoulder. Wear on the axe it was made from carries over.

| Metal | Damage |
| --- | --- |
| Copper | 6.5 |
| Bismuth, tin, black bronze | 7.25, 7.75, 8 |
| Iron, meteoric iron, steel | 8.5, 9, 9 |
| Titanium | 18 |

A Stable or Unstable Beacon works on it as on the Great Sword, with the same bonuses.

The swing is its own animation (`src/GreatAxe.cs`): the game times a blow by its animation, so `SwingSpeed` there sets how slow the axe is.

## Springs and bear traps

Neither needs a manual or a Master Smith Reference.

**Springs.** Clay-form a Spring Mold (blue, red or fire clay), fire it and pour in 100 units of tin bronze, bismuth bronze, black bronze, iron, meteoric iron, steel or titanium. That gives two springs. Bronze can be melted anywhere. Iron and meteoric iron need the [Metallurgy Furnace](#metallurgy-furnace) with coke, steel and titanium also a bellows. With RetroTale installed, titanium has to be melted in its Molten Furnace instead. A new spring is brittle until it has been tempered three times. Each time, heat it in a forge to 550–700 °C (400–550 °C for bronze), take it out and let it cool in the air to 200 °C. Going hotter or cooling it in water wastes that round, but never breaks the spring.

Use a finished spring on a door, gate or trapdoor. It then shuts itself three seconds after opening, and waits while anyone stands in the way. One spring is enough for a double door. Sneak and use a hammer to take the spring off. Crude doors are too flimsy for one.

**Bear traps** come in iron, meteoric iron, steel and titanium. Cast two jaws in a Bear Trap Jaw Mold (100 units each), with metal melted in the Metallurgy Furnace (titanium in the Molten Furnace if RetroTale is installed). They cannot be forged. Craft them with a metal plate between and a tempered spring below, all of the same metal. Forging the titanium plate takes Titan Smithing, like all titanium on an anvil.

| Metal | Damage when it snaps |
| --- | --- |
| Iron | 8 |
| Meteoric iron | 10 |
| Steel | 12 |
| Titanium | 14 |

Place the trap on solid ground, then sneak and hold right-click to open it. Sneak and use meat, other protein, eggs or fruit to bait it: animals that eat it will come. Sneak with an empty hand to shut it safely. Touching an open trap without sneaking sets it off.

It catches everything that steps on it: animals, rust creatures and players, its owner included. The victim cannot walk away, and loses 1 more health every four seconds. Anyone, the victim too, can pry a sprung trap open by holding right-click for three seconds. A bear trap never wears out or breaks. Crafting one with a hammer gives back 45 metal bits.

## Spike wall trap

A wall of sharpened stakes that lies flat behind a tripwire and springs up into whatever walks into it. No manual needed.

1. **Palisades.** The game has no recipe for them, so the mod adds two. An axe with a log beside it and another log below that gives two palisades. An axe and a log above two sticks gives two sharpened wooden stakes.
2. **Wooden wall.** Three palisades (or three sharpened stakes) in a row, a rope under the first and the last.
3. **Tips.** Three spearheads of one material above a wooden wall, knapped or metal. Three Wall Spikes do the same: forge them on an anvil, one ingot makes three. Titanium takes Titan Smithing.
4. **Spring.** Use a tempered spring of any metal on a placed wall. It then sets itself again eight seconds after everyone has moved away. Sneak and use a hammer to take it out.

It deals twice the melee damage of the spear of the same material, read from the game's own spears. There is no wooden spear, so wood matches stone.

| Tips | Damage | Durability |
| --- | --- | --- |
| None (wood) | 3.5 | 15 |
| Chert, granite, andesite, basalt, peridotite | 3.5 | 20 |
| Flint, obsidian | 4, 4.5 | 25, 30 |
| Copper | 5.5 | 40 |
| Bismuth, tin, black bronze | 6.5, 7.5, 8 | 65, 60, 70 |
| Iron, meteoric iron, steel | 8.4, 8.6, 8.8 | 90, 100, 140 |
| Titanium | 9.68 | 175 |

The spikes point the way you look when you place it. Sneak and hold right-click to set it, sneak with an empty hand to raise it safely. Touching a set wall without sneaking sets it off. Up to 16 walls side by side that face the same way are set, raised and sprung together. Everyone in reach is hit once, by the wall they are closest to, and only walls that hit wear down. It hits everything, its owner included, but not before whoever set it has stepped clear once. Chicks, grubs and butterflies are too small to trip the wire. A worn-out wall leaves 10 metal bits, or 3 sticks.

## Titanium

Titan Smithing opens every steel tool head, weapon head, chain, scale, plate and shield recipe to titanium. The finished tools, weapons, arrows, shields and armor use the game's own recipes.

| Compared with steel | Titanium |
| --- | --- |
| Durability | 1.25× |
| Mining speed and damage | 1.1× |
| Armor protection | The same |
| Armor penalties | Half |

The game itself has no titanium tools, so the mod adds them when the world loads. Titanium cannot be cast in the game's tool molds or quenched, only in molds for springs, trap jaws and ingots. Otherworldly Smithing keeps its own way to reforge steel blades with titanium.

## Finishing Table

Place a sword, spear, or another weapon in the center bed. The same table also accepts weapons from other mods that use the game’s weapon tag. Right-click a tray with a part to stage it. Use the tray with an empty hand to retrieve a part. Use a hammer on one tray to fit its queued parts, or sneak-use a hammer to fit all queued parts.

| Work area | Parts |
| --- | --- |
| Center bed | Blade or complete weapon |
| Guard tray | Quillon block, quillons, rings and loops, emblem, adornment and encrusting |
| Grip tray | Connector, end cap, grip piece, wrap, riser, ferrule, hilt adornment and encrusting |
| Far-left tray | Pommel or beacon pommel, and peen |
| Back rack | Beeswax, resin or charcoal coat |
| Far-right recess | One Factor per weapon |

Use leather, flax twine, rope, or copper wire for wraps. Clear quartz and loose gems fit as inlays. Replacing a fitting returns the old part. Coats are consumed. Beacon pommels still require the manual and a nearby Master Smith Reference. Fittings appear in item tooltips. HephTech blades also render fitted parts and coats.

![Finishing Table overhead concept](docs/finishing-table-concept.png)

[Weapon parts and design](docs/weapon-design.md)

## Factors

Set a weapon in the center, place a Factor in the far-right recess and use a hammer on the recess. Fitting a replacement returns the previous Factor. The Factor follows the weapon, and supported projectiles remember the Factor present when fired.

The Steel Huskblade recipe uses three steel plates above two sticks and a coil of rope. Its stronger Factor effect is listed on the finished weapon. This first recipe makes the Huskblade usable while the casting workflow is still pending.

| Factor | Standard weapon | Huskblade |
| --- | --- | --- |
| Rungin | Up to +2 damage | Up to +4 damage |
| Darkness | 15% aggro disruption chance | 30% |
| Machine | Up to +50% damage as durability falls | Up to +100% |
| Fungus | 2× damage to animals and fungal creatures | 3× |
| Vigilant | 10% chance of 3× damage | 15% chance of 3.5× |
| Divine | 2× damage to rust and fungal creatures | 3× |
| Heatsink | Heal 0.5 health per hit with an offhand light | Heal 1 |

Rungin, Darkness, and Machine have vanilla creature drops. The other Factors hook their named companion creatures when present. Terror, Crystalline, and Mutant are future additions.

## Cauldron casting

Clay-form the inverse of a lidless Storage Vessel from fire clay, fire the mold in a pit kiln, and place it on the ground. Pour 600 units of copper, tin bronze, bismuth bronze, or black bronze. Let it cool and break the mold to extract the matching metal Cauldron. The Cauldron itself has no grid or clay-forming recipe. It cooks and holds up to 144 servings using the firepit cooking interface.

## Heat Rack

Craft with seven Metal Scraps and two Cobblestone blocks. Each of the six shelves holds one flat rackable tool mold or three ingot molds. Right-click the selected shelf to store or retrieve an empty mold. To transfer a single placed mold (including its metal), sneak-right-click the rack side touching it with an empty hand. Repeat with a clear supported space beside the rack to place the mold back. Unpair double ingot molds before transferring. The rack increases the normal mold cooling rate by 15% while the mold is stored.

## Metallurgy Furnace

The center takes fuel. Sneak-right-click it with an empty hand to light one fire supplying both bays. At either side, the top takes a fired crucible, then up to four stacks of compatible smelting ingredients. Empty-hand use removes the last charge, then the crucible. The bottom takes a fired mold. Empty-hand use of the middle pour control pours only that bay's molten metal into its mold, leaving excess in the crucible. Removing a crucible does not require pouring.

Use a Crucible Shank on a side to lift a filled mold, then use it on a free Heat Rack shelf. Flat and ingot molds fit the rack. For deep molds, sneak-use the loaded Shank on a supported clear block face to place the mold back on the ground. The Shank preserves fill level and temperature. The furnace uses existing smelting and alloy recipes. The separate mixing control uses the recipes in assets/hephtech/config/metallurgymixes.json.

Coke reaches 1487 °C in this furnace, which melts iron and meteoric iron. Place any bellows against a side of the furnace, pointing at it, and coke reaches 1682 °C, which also melts steel and titanium. If RetroTale is installed it stops at 1667 °C, 1 °C too little to melt titanium, because only RetroTale's Molten Furnace does that. A crucible of titanium already melted there can be put in, though: with coke and a bellows it stays liquid, or turns liquid again if it cooled on the way, and can be poured into the mold. The bellows only has to be there, it doesn't need pumping. Other fuels keep their normal heat. These metals can be cast in ingot molds and in this mod's own molds. The game's own tool molds do not take them, so their tools are still forged.

For the starter mix, load an empty fired crucible with exactly one powdered charcoal in one bay. In the other bay, hold at least 100 units of molten copper. At 1,100 °C or hotter, sneak-right-click the source bay's middle control with an empty hand. It transfers 100 units to make 100 units of Carbon Copper. Excess copper stays in the source, and the result can be cast into an ingot. Normal right-click still pours into the source bay's mold. Carbon Copper is a fictional starter material and has no tool progression recipes.
