<!-- User-facing text must use translation keys only, including English. Edit language resources first. -->
# Hey Yak milestones

Verified successes on the owner's computer, newest first. Each line names the version, what was proven and the evidence. A milestone is a proven point to improve from, not a claim of universal support.

## 2026-12-28 — Step-by-step website task with the expert (alpha.700–702)

First complete multi-step website task carried out end to end by Yak with the expert's guidance, one step at a time, exactly as a person does it by hand.

- **Task 1 (alpha.700):** "search Yad2 for a Skoda Octavia from 2015 to 2019". Maker, model, from year, until year and Search were set in 13 rounds; the page title became the Skoda Octavia 2015–2019 results. Google said done; that version did not yet know the words and went on (fixed in alpha.701).
- **Task 2 (alpha.701):** "search Yad2 for a Hyundai i30 from 2012 to 2016", on the same page with Skoda still chosen. Yak removed Skoda, chose Hyundai, i30, from 2012, until 2016, pressed Search; the page title became the Hyundai i30 2012–2016 results. The expert said "It is done" and Yak stopped by himself. 13 rounds, 191 seconds.
- **How it works:** with several screens Yak asks the expert which one the task is about. Each round sends one picture, the window with a number on every element on the left and the same window clean on the right. The expert answers with one step, `press "label" [number]` or `type "text" into [number]`, and Yak acts on exactly that element by its place. After the step Yak says whether a list opened or closed; an opened list is framed and the rest darkened. A list that closed is opened again first. Hidden tick boxes take the place of their visible text.
- **Limits:** about 9–14 seconds per round, mostly the expert's answer. Proven on one site (Yad2) with the global mechanism; other sites not yet verified. The success report of alpha.702 not yet seen in a run.
- **Commits:** e21940f (688) … dfeb829 (702).
