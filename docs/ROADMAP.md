# Roadmap

Step 1, the scaffold and first deploy, is described in [PLAN.md](PLAN.md). These steps follow it.

**Milestone 1, a full game at the table, is reached**: start from an army list, track both sides through seven turns with reminders for every special rule, and log the result.

2. **Data mining** — `Kompanion.Importer` console tool, described in [IMPORTER.md](IMPORTER.md). The unit entries of all five factions are done. Army special rules and special platoons are still to do.
3. **Catalog and accounts** — done: units in the database, accounts that anyone can create (or by invitation only, with `INVITE_ONLY`), and unit pages that only signed-in players can open.
4. **Rules-reminder engine** — done, including the special rules that only the rulebook explains. See [REMINDERS.md](REMINDERS.md) for what is missing.
5. **Army list builder** — done for units, options, limits and points, saved to the account, printable, and playable. Still to do: which units each platoon needs or allows. That is in the rulebook (pages 164 to 171), with one special platoon in each army list except the Soviet Bloc's.
6. **In-game tracker** — done: both sides' orders, pins, casualties, Rift Dice and turns, saved in the browser and to the player's account. Finishing a game fills in the log with both armies, the turn and what each side lost. Still to do: vehicle damage results, and a second device for the opponent.
7. **Rules quick reference and campaign/game log** — done. The log is private to each player. Sharing a campaign between players is not built.
8. **Order guide** — started. Fire, Advance and a sprung Ambush are explained step by step for the unit in hand, and every order says what it would do before it is given. Weapons show their numbers from the rulebook's charts. See [REMINDERS.md](REMINDERS.md). Still to do, in this order:
   - Run and assault, then Close Quarters
   - Ambush, Rally, Down, and the start and end of a turn as steps
   - shooting at vehicles, with their damage results
