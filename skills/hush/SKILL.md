---
name: hush
description: Ask the person for secrets (API keys, tokens, passwords, connection strings) through the local hush program, which opens a pop-up on their Windows PC, instead of asking them to paste values into chat. Use every time a task needs a credential, also when it was given before - a missing API key, an unset variable, a .env file that needs a value, or a secret for a Cloudflare Worker (instead of wrangler secret put).
---

# hush

Anything pasted into chat stays in the transcript. `hush` keeps the value out of it.

The program sits beside this file. In every command below, write its full path in place of `hush`:

- Bash: `"${CLAUDE_SKILL_DIR}/hush.exe" run ...`
- PowerShell: `& "${CLAUDE_SKILL_DIR}/hush.exe" run ...`

1. **`hush run`**, the default. Runs one command with the values as environment variables.

   ```sh
   hush run OPENAI_API_KEY --reason "Run the billing tests" -- npm test
   ```

   Name the program for scripts: `-- bash ./sync.sh`, `-- powershell -File sync.ps1`.

2. **`hush cloudflare KEY...`** for secrets of a Cloudflare Worker. Run it in the Worker's folder, instead of `wrangler secret put`. It uses the project's wrangler and sets all keys in one go. A changed secret is live at once, so it needs the same go-ahead as a deploy. Options for wrangler go after `--`:

   ```sh
   hush cloudflare RESEND_API_KEY STRIPE_SECRET_KEY --reason "Let the shop send receipts" -- --env staging
   ```

   Add `--pages` for a Pages project, with `-- --project-name NAME`.

3. **`hush write FILE KEY...`** when the project reads a dotenv file. First check that git ignores the file (`git check-ignore FILE`). If it does not, say so instead.

4. **`hush get KEY...`** only for values that are not secret. They are printed, so they enter the transcript.

Ask for everything a task needs in one go. Use the exact variable names the code reads. Add a hint after a colon if the person may not know where to find a value: `"GITHUB_TOKEN:Fine-grained, contents read"`. Keep `--reason` to one short, true sentence.

Hush keeps keys per project, named after the git repository, and fills them in the next time. So ask again whenever you need one; the person only presses Enter. `hush list` prints the project and name of each kept key. Use the same name each time. Never read them from Windows Credential Manager yourself.

The note waits until the person answers. Run it in the foreground with the tool timeout at 600000 ms, and pass `--timeout 570` so the note leaves before the tool gives up.

| Exit status | Meaning | Then |
| --- | --- | --- |
| 0 | Provided. For `run`, any status is the command's own | Continue |
| 1 | The person canceled | Ask in chat whether to go on without it. Do not open the note again unasked |
| 2 | Usage error | Run it with `--help` |
| 124 | Timed out | Tell the person the note expired |

Never print, log or commit the values, never pass them as command arguments, and never run a command whose purpose is to show them. It needs the person's own Windows desktop, so it does not work over SSH, in CI or in containers.
