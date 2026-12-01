<h1 align="center"><img src="assets/blink-logo.png" width="155" alt="Blink"></h1>

<p align="center">A Windows desktop pet that messages you about tasks and deadlines.<br>Reminders and personality settings work offline.</p>

## Try Blink on Windows

Download and extract the [Windows ZIP](https://github.com/w313nnn/Blink/blob/main/dist/Blink-Windows-Prototype.zip), then open **Blink.exe**. Click the floating pet and type something like “Remind me to stretch in 20 minutes.” To hear the chime right away, choose **More → New reminder → Test in 10 seconds**.

## See Blink in action

| Reminder chat | Customize your pet |
| --- | --- |
| <img src="assets/demo/chat.png" width="390" alt="Blink chat with a scheduled reminder, a check-in, and a completed task"> | <img src="assets/demo/customize.png" width="345" alt="Customize pet dialog with Playful selected and a live reply preview"> |

Reminders appear in one chat and can also play a chime and show a desktop banner. Click a reminder to reply to its task. When you say you’ve finished, Blink updates your local checklist.

Choose **Calm**, **Playful**, **Curious**, **Clever** or **Direct** to change Blink’s wording, eyes and movement. Change it in **Customize pet** or ask in chat, such as “Could you be calmer?” or “Use fewer emojis.”

The [guide](GUIDE.md) walks through reminders, deadlines, personality settings, notification sounds and optional local AI.

## Build from source

On Windows with .NET Framework 4.8, run `build.cmd` to build **Blink.exe**. Run `tests/run.cmd` for the test suite. Set `BLINK_DATA_DIR` to an empty test directory before opening Blink to start with a fresh profile.
