# Reminders

The Play page shows what matters for a unit at each point in a turn. The logic is in `src/Kompanion.Core/Reminders`, and the text is in the JSON files under `Content`.

## How a reminder is chosen

A reminder says when it applies:

- **at:** the moments it belongs to, such as `BeforeOrder`, `Fire`, `UnderFire` or `TurnEnd`
- **when:** conditions on the unit or army, such as a special rule, a Rift enhancement, pins, or the face of its Rift Dice. Every condition given has to hold.

`ReminderEngine` also works out a few from the unit's own numbers: the Order Test target, how far it moves, and its Surging and Exhausted effects.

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

The rulebook is not a free download, so it is not fetched by anything here. To check a reminder against it, put your own copy in `data/raw`, which Git ignores.

## What is missing

Every special rule that a unit in the five army lists has now has a reminder. A rule that a later edition adds will be listed by name on the unit page in a game until someone writes one.

Special platoon rules are not covered.
