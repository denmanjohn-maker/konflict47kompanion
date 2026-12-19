# Reminders

The Play page shows what matters for a unit at each point in a turn. The logic is in `src/Kompanion.Core/Reminders`, and the text is in the JSON files under `Content`.

## How a reminder is chosen

A reminder says when it applies:

- **at:** the moments it belongs to, such as `BeforeOrder`, `Fire`, `UnderFire` or `TurnEnd`
- **when:** conditions on the unit or army, such as a special rule, a Rift enhancement, pins, or the face of its Rift Dice. Every condition given has to hold.

`ReminderEngine` also works out a few from the unit's own numbers: the Order Test target, how far it moves, and its Surging and Exhausted effects.

## The order guide

For Fire and Advance, the Play page goes through shooting one step at a time instead of showing one list. `GuideBook`, in `src/Kompanion.Core/Guide`, builds the steps. Their text is in `Guide/Content/shooting.json`, held to the same rules as reminders.

- Before an order is given, each order button says what it would do for that unit now, including its Order Test number.
- Each step shows what the unit's own numbers say (the number it needs to hit, its weapons), then the reminders that belong to it.
- If the opponent's side is tracked, the player can say which unit is the target. Its rules and numbers then show in the steps where they matter. This changes nothing in the game.
- A reminder says where it belongs with `step`, such as `hit` or `cover`. One with no `step` is shown in a last step, so nothing is left out.
- `hit` is a modifier to the roll to hit. It is counted only when the reminder has a `when`, because then the unit's state decides it. Without a `when` (point-blank range), the guide shows the number beside the main one.

The guide only explains. Pins, casualties and Rift Dice are still changed by hand.

The guide shows each weapon's range, Shots and Pen from the rulebook's Weapons Charts, once someone has [imported them](IMPORTER.md). `WeaponMatcher` finds the chart weapon in the army list's own words, such as "1x Forward-facing, Hull-mounted MMG". Until then, and for a weapon it cannot find, the guide gives the name alone. On a vehicle, machine guns show half their Shots and the Team and Fixed rules are left off (rulebook, page 114).

## Writing one

- Use our own words, not Warlord's. State the effect, and leave the details to the official document.
- Give a `source` that you have read. Never write one from memory or from another game, even a related one.
- Mark it `important` only if forgetting it would change what a player does now.

Everything in these files is public, in the repository and in the web app.

## Sources

| Document | Used for |
|---|---|
| Quick Reference (October 2025) | Turn, orders, shooting, close quarters, Rift weapons |
| FAQ & Errata v1.5 (December 2026) | Rules it clarifies or changes |
| Field Manual (September 2025) | Order Tests, Ambush, Rally. Its missions simplify some rules. |
| Army lists (December 2026) | Army rules, unit rules, Rift enhancements |
| Rulebook (2nd printing, February 2026) | Unit and vehicle special rules, Medics, Gun Shields, Flak, and which Rift Die counts |

Nothing here fetches the rulebook. To check a reminder against it, put a copy in `data/raw`, which Git ignores.

## What is missing

Every special rule that a unit in the five army lists has now has a reminder. A rule that a later edition adds will be listed by name on the unit page in a game until someone writes one.

Special platoon rules are not covered.
