<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/branding/blink-logo-dark.png">
    <img src="assets/branding/blink-logo.png" width="155" alt="Blink">
  </picture>
</h1>

<p align="center">A personal assistant on your Windows desktop that remembers your tasks, progress and deadlines.<br>Task tracking, reminders and personality settings work offline.</p>

## Try Blink on Windows

Download and extract the [Windows ZIP](https://github.com/w313nnn/Blink/releases/latest/download/Blink-Windows-Prototype.zip), then open **Blink.exe**\
Click the floating pet and type something like “Remind me to stretch in 20 minutes.” \
To hear the chime right away, choose **More → New reminder → Test in 10 seconds**

## Blink on Your Desktop

| Reminder chat | Customize your pet |
| --- | --- |
| <img src="assets/demo/chat.png" width="390" alt="Blink chat with a scheduled reminder, a check-in, and a completed task"> | <img src="assets/demo/customize.png" width="345" alt="Customize pet dialog with Playful selected and a live reply preview"> |

Reminders appear in one chat and can also play a chime and show a desktop banner. Click a reminder to reply to its task. When you say you’ve finished, Blink updates your local checklist.

## From A Reminder to A Plan

Tell Blink what to remember and ask where things stand later. It saves notes with each task and shows the latest updates alongside the task status and timing.

| Say this in chat | What Blink does |
| --- | --- |
| “Remind me to send the invoice in 25 minutes.” | Saves the task and confirms the check-in time. |
| “Add a note to send the invoice: Waiting for the final amount.” | Adds the update to that task and its checklist entry. |
| “What do you remember about send the invoice?” | Shows the task status, scheduled time and recent notes. |
| “Mark send the invoice urgent.” | Marks it urgent and says why it now takes priority. |
| “What should I focus on next?” | Picks a task and explains where it ranks. |

Blink puts overdue deadlines first. Next come tasks you’ve marked urgent or that are due within an hour, followed by deadlines within 24 hours. Urgent and overdue reminders carry a label in chat.

<img src="assets/demo/assistant.png" width="390" alt="Blink saves an urgent invoice reminder and explains why it should come first">

## One Task, Five Personalities

Here’s how each setting checks in on the same task, **Review notes**.

| Personality | What Blink sends | How it reacts |
| --- | --- | --- |
| **Calm** | How’s “Review notes” going? I said I’d check in with you. | A gentle smile and small movements |
| **Playful** | Hey, how’s “Review notes” coming along? Still working on it? 👀 | A bigger smile, quicker blinks, and a wink after a successful update |
| **Curious** | How are you getting on with “Review notes”? What’s left to do? | A tilted gaze and wide eyes when it understands |
| **Clever** | Time to check “Review notes”. What’s the next step? | Focused eyes and a soft smile after an update |
| **Direct** | Checking in on “Review notes”. How far did you get? | A steady look and a brief smile after an update |

![Blink’s actual eye expressions at rest and after a successful update, across all five personalities](assets/demo/personality-eyes.png)

## Pair A Personality With A Characteristic

With **Playful** selected, both versions below send the same playful check-in. The characteristic changes what you see on the desktop while Blink sends it.

| Characteristic | What you see with Playful |
| --- | --- |
| **Sleepy** | Droopy resting eyes, slower blinks, and smaller movements |
| **Energetic** | Larger eyes when open, faster blinks, and more movement |

Open **Customize pet** to mix the settings and preview the result.\
The **ⓘ** buttons explain each setting. \
You can also say “Could you be calmer?” or “Use fewer emojis” in chat.

The [Blink guide](docs/GUIDE.md) walks through reminders, deadlines, personality settings, notification sounds and optional local AI.

## Build From Source

On Windows with .NET Framework 4.8, run `build.cmd` to build **Blink.exe**\
Run `tests/run.cmd` for the test suite.\
Set `BLINK_DATA_DIR` to an empty test directory before opening Blink to start with a fresh profile.

## Report a bug

If something goes wrong, [open a GitHub issue](https://github.com/w313nnn/Blink/issues/new/choose). Describe what you did, what you expected, and what happened so the maintainer can review it.

## License

© 2026 w313nnn

Blink’s source code is available under the [MIT License](LICENSE). You can reuse and modify it, including for commercial purposes. Keep the copyright and permission notices with copies or substantial portions of the software.

See the [trademark policy](TRADEMARKS.md) for how to refer to Blink and distinguish modified builds from official ones.
