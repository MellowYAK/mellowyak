# Hey Yak · Windows companion · 0.1.0-alpha.704

Hey Yak is a personal assistant for Windows. You say or write what you want, and Yak does it in your programs: it opens, clicks, types, reads and checks. It is made for everybody, and first of all for people who cannot easily use a mouse or a keyboard.

This is an early version. It can make mistakes, so look at the result of anything important.

## Start

1. Open Hey Yak.
2. Choose where Yak thinks: a model on your own computer, or a cloud service with your own key. A model on your computer is free and private. It needs a good graphics card.
3. Write or say what you want, for example "open Notepad and write a shopping list".
4. Press Stop at any time to end a task.

## What you can do

| You want to | Where |
|---|---|
| Give Yak a task | The chat, by voice or in writing |
| Decide what Yak may do without asking | Settings, Permissions |
| Choose, download and tune a model | The model studio |
| Compare models and inference engines | The model studio, Compare |
| Test Yak on real tasks | The practice studio |
| See or delete what Yak remembers | Settings, Memory |
| Save everything before Windows is installed again | Settings, Memory, Backup |
| See what cloud models cost | Settings, Costs |

## Guides

Each guide says what a part does, when to use it, how, and what to do when something goes wrong. The same text opens inside Yak with the button "How does this work?".

- [English guides](docs/guides/en/README.md)
- [Руководства на русском](docs/guides/ru/README.md)

More guides are being written. A new part is finished only when it has one.

## When something does not work

- Yak stopped in the middle: say or write "continue", or give the task in smaller steps.
- No answer from the model: open the model studio, and check that a model is chosen.
- Help for a report: Settings, Help, Make a file for support. It holds no keys.

## For developers

- [Changes](CHANGELOG.md) and [version history](docs/VERSION_HISTORY.md)
- [Disclaimer](DISCLAIMER.md) and [third party notices](THIRD_PARTY_NOTICES.md)
- Texts live in `languages.txt`. The guide files are written from it with `tools/make_guides.py`.
