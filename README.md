# Hush

A raccoon burglar climbs down your screen, holds up a note and politely asks for your API key. You type it, it covers its eyes (and peeks a little), and the key goes straight to the command that needs it. Your coding agent never sees it in the chat.

One small `hush.exe` for Windows 10 and 11.

**To install:** double-click `hush.exe`, type anything and hand it over. With "Add me to Claude Code" ticked, it copies itself into your Claude Code skills, and Claude Code asks for keys this way from then on. Pick the raccoon or the dog there. `hush install --character dog` does the same without the show. To remove it, delete your kept keys in `hush keys`, then `%USERPROFILE%\.claude\skills\hush`, "Hush keys" in the Start menu and the hooks if you added them.

```sh
hush run OPENAI_API_KEY --reason "Run the billing tests" -- npm test
hush cloudflare RESEND_API_KEY STRIPE_SECRET_KEY --reason "Let the shop send receipts"
hush write .env.local STRIPE_SECRET_KEY "STRIPE_WEBHOOK_SECRET:Stripe dashboard, Webhooks"
hush get AWS_REGION --format powershell
hush keys
```

- `run` starts the command with the values in its environment and returns its exit status.
- `cloudflare` sets the values as secrets of the Worker in this folder, with your own `wrangler` and its sign-in. They go to `wrangler secret bulk` through its input, so they never touch the disk or a command line. `--pages` is for Pages, and options for wrangler go after `--`, such as `-- --name shop`. Cloudflare puts a changed secret live at once.
- `write` merges the values into a dotenv file that only you and Windows itself can open.
- `get` prints the values, so the agent sees them. Not for secrets, and never kept.
- `keys` opens the window with your kept keys, also "Hush keys" in the Start menu. Add, replace or delete them there, or copy the text of a `.env` file and add all of it. `list` prints the names, never the values.
- `--character` is `raccoon`, `dog` or `none`. Without it you get the one you installed with, or the one named in `HUSH_CHARACTER`.
- `--timeout SECONDS` gives up with exit status 124. Canceling is 1, a usage error is 2.

In the note, Enter moves to the next empty field and hands everything over when all are filled. Esc cancels. For well-known keys, such as `OPENAI_API_KEY` or `STRIPE_SECRET_KEY`, "Get a key" opens the page where you make one, and the note tells you when what you pasted looks like some other key. The list is in `src/Known.cs`. If another window has the keyboard, the note says "Click this note before you type". Drag the note to move it. When several agents ask at once, their notes come one after the other.

## Kept keys

With "Keep for PROJECT" ticked, the values stay in Windows Credential Manager, which encrypts them for your Windows user on this PC. The project is the git repository you are in, or the folder, or `--project NAME`. The next time an agent asks for the same key, the note still comes, already filled in, and you only press Enter. So nothing is used without you seeing it. A key kept for another project is one click away.

## Every time, not only when the agent thinks of it

The skill tells Claude Code when to use hush. To make sure of it, `hush hooks` prints a `hooks` block for `%USERPROFILE%\.claude\settings.json`. Merge it with what is there. Then every session is told about hush when it starts, and a session that asks for a key in the chat, or runs something like `wrangler secret put` that waits for you to paste one in a terminal, is sent to hush instead. It recognizes the usual ways to ask, not every possible one.

## What it does not protect against

- The command you run can print its own environment. Read the "Goes to" line before you hand anything over.
- Kept keys can be read by any program running as you, agents included, if it goes looking for them. Untick the box for keys that matter most.
- The `.env` file of a project is still readable by the agent that works there. `run` and `cloudflare` leave no file behind.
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
