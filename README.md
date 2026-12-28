# Hush

A raccoon burglar climbs down your screen, holds up a note and politely asks for your API key. You type it, it covers its eyes (and peeks a little), and the key goes straight to the command that needs it. Your coding agent never sees it in the chat.

One small `hush.exe` for Windows 10 and 11.

**To install:** double-click `hush.exe`, type anything and hand it over. With "Add me to Claude Code" ticked, it copies itself into your Claude Code skills, and Claude Code asks for keys this way from then on. Pick the raccoon or the dog there. `hush install --character dog` does the same without the show. To remove it, delete `%USERPROFILE%\.claude\skills\hush`.

```sh
hush run OPENAI_API_KEY --reason "Run the billing tests" -- npm test
hush write .env.local STRIPE_SECRET_KEY "STRIPE_WEBHOOK_SECRET:Stripe dashboard, Webhooks"
hush get AWS_REGION --format powershell
hush demo --character dog
```

- `run` starts the command with the values in its environment and returns its exit status.
- `write` merges the values into a dotenv file that only you and Windows itself can open.
- `get` prints the values, so the agent sees them. Not for secrets.
- `--character` is `raccoon`, `dog` or `none`. Without it you get the one you installed with, or the one named in `HUSH_CHARACTER`.
- `--timeout SECONDS` gives up with exit status 124. Canceling is 1, a usage error is 2.

If another window has the keyboard, the note says "Click this note before you type". In the note, Enter moves to the next empty field and hands everything over when all are filled. Esc cancels. For well-known keys, such as `OPENAI_API_KEY` or `STRIPE_SECRET_KEY`, "Get a key" opens the page where you make one, and the note tells you when what you pasted looks like some other key. The list is in `src/Known.cs`. Drag the note to move it. "Remember on this PC" keeps values in Windows Credential Manager, and a small key button fills them in next time.

## What it does not protect against

- The command you run can print its own environment. Read the "Goes to" line before you hand anything over.
- Remembered values can be read by any program running as you, agents included. Leave the box unticked for keys that matter.
- `.exe` files that are not code-signed get a Windows SmartScreen warning when downloaded with a browser.

## Build

Needs any recent .NET SDK, on Windows or Linux. The app itself runs on .NET Framework 4.8, which is part of Windows.

```sh
dotnet build hush.csproj -c Release -o out
powershell -STA -ExecutionPolicy Bypass -File tests/e2e.ps1   # drives the real app, so leave the keyboard alone
```

To add a character, draw `src/NAME.svg` with the same group ids as `src/raccoon.svg` and add the name in `src/Request.cs`.

## Agents

`skills/hush/SKILL.md` tells an agent when and how to use it. The program carries a copy and installs it for Claude Code. For another agent, put `hush.exe` next to that file in its skills folder.

## Credit

A Windows take on [query](https://github.com/R44VC0RP/query) by Ryan Vogel, which is for macOS. The commands and the agent skill follow it. The code here is new and the MIT license of the original is in `LICENSE.query`. The idea of a character handing over the prompt is from [cheaty's post](https://x.com/cheatyyyy/status/2136910709091082720).
