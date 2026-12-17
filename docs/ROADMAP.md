# Roadmap

Step 1, the scaffold and first deploy, is described in [PLAN.md](PLAN.md). These steps follow it.

2. **Data mining** — `Kompanion.Importer` console tool. A manifest of the official PDF addresses and edition dates → download → text extraction (UglyToad.PdfPig) → per-faction parsers → `data/extracted/<faction>.json` committed to the repo. Parser warnings are listed for manual correction. United States first, then the other four factions.
3. **Catalog and accounts** — data model (`Faction`, `UnitProfile`, `Weapon`, `SpecialRule`, each carrying its source document and edition date), migrations, seeding from the committed JSON, sign-in, and reference browser pages.
4. **Rules-reminder engine** — `Kompanion.Core`. Reminder rules are data:

   ```json
   {
     "id": "order-test-when-pinned",
     "trigger": "UnitActivating",
     "when": { "pinsAtLeast": 1 },
     "text": "This unit has pins: it must pass an order test before acting.",
     "source": { "doc": "Quick Reference", "page": 0 },
     "severity": "important"
   }
   ```

   - Triggers: `TurnStart`, `DieDrawn`, `UnitActivating`, `OrderGiven`, `Shooting`, `TakingHits`, `Assault`, `MoraleCheck`, `TurnEnd`.
   - Conditions: unit has a named special rule, unit type, order given, pin count, down, damaged, faction.
   - A pure function takes the game state, the event and the active unit and returns the reminders to show. A unit's special rules surface automatically at the steps they apply to.
   - The example above is illustrative; real entries carry the correct page reference.
5. **Army list builder** — lists, entries and options, live points and platoon-slot validation, print view.
6. **In-game tracker** — order dice, pins, casualties, round tracking, an append-only event log, and the reminder panel driven by step 4.
7. **Rules quick reference and campaign/game log.**
