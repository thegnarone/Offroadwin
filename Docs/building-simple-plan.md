# Simpler building: plan (Fable review, 2026-12-20) — waiting for Kyle's OK

Kyle's ask: too many menus; frame first and everything hangs off it; category menus (frame, axles, wheels...) with sub-menus; the build tells you what it still needs. Design bar: "simple enough where a child could build something, but complex enough for someone to really deep dive and build a complex machine."

## Findings (checked in code)
- The drawing screen shows about 60 things at once: top bar, a long PARTS list (5 beam sizes, 8 kinds, empty "none in the bin" rows), a right panel (7 stats, a needs checklist, 11 how-to lines), 12 bottom buttons, plus joint dots and snap dots.
- "What does it still need" is written in five places that disagree (NextStep, TO DRIVE IT NEEDS, FirstSteps, BuildCard, OwnGearComplete). For example one asks for a tank and the other does not.
- Expert controls (views, grid levels, mirror, stress, stretch, beam sizes) sit beside beginner ones. Words still say "tube" and "steel" though the start is wood.
- By hand: R means three things; the shelf is a flat list; nothing says what's needed once the first-steps card is done.

## Design
1. One guide (Building/BuildGuide.cs, pure C#): the ordered list of what the build needs, each with its category, done or not, why it's blocked, and where it goes. Everything else reads it.
2. Categories in the mount table: Frame, Axles and suspension, Wheels, Engine and fuel, Seat, Extras.
3. Drawing screen, simple by default: six big category buttons that tick when done (the menu is the checklist); the build glows where the next part goes; bottom bar is Undo, Test drive, Done and one "Workshop tools" switch. Workshop tools brings back views, levels, mirror, stress, stretch, beam sizes, stats and keys.
4. By hand uses the same groups and words: shelf offers the next needed part first, R only swaps timber and steel, a small "Still needs" card at the build.
5. Co-op: nothing new on the wire; the guide is worked out from the blueprint every PC has.

Pushback: grey out parts that don't fit yet, with the reason, instead of hiding them; suggest an order, never force it; the tick means "enough to drive"; leave the factory-truck slot panel out of this.

## Steps (each playtestable)
1. BuildGuide + tests; top bar, checklist and FirstSteps read it.
2. Declutter: Workshop tools switch, slim bottom bar, "beam" not "tube".
3. Category buttons with ticks.
4. Glow where the next part goes.
5. Guided frame (most feel-dependent).
6. By hand: shelf, rack, prompt, Still needs card.
7. One-line strength advice in simple mode.
