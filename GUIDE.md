# Blink guide

## Run your first reminder

1. Download the [Windows ZIP](https://github.com/w313nnn/Blink/blob/main/dist/Blink-Windows-Prototype.zip), extract it and open **Blink.exe**. If an older copy is running, right-click the pet and choose **Quit Blink** first.
2. Click the floating pet to open chat. Select **More → New reminder → Test in 10 seconds**, then choose **Hide** to close the editor.
3. When the chime plays and the red dot appears, click the pet or notification to open the message. The dot clears once you view the reminder. Reply “Got it” to finish the test.

Keep Blink running and your PC awake for on-time reminders. It delivers overdue ones when it resumes.

## Ask for a reminder

Try any of these in chat.

- “Remind me to stretch in 20 minutes.”
- “Remind me to review my notes after 1.5hrs.”
- “Call Mum tmr morning at 9.”
- “Remind me to do my assignment ASAP.”
- “Submit the report by this Friday at 16:30.”

Blink understands short times such as `15s`, `1h 30m` and `1.5hrs`. You can enter a date as `YYYY-MM-DD` or `DD-MM-YYYY`. If you say “tonight” or “the first week of July”, Blink asks for a more precise time and keeps the task you gave it. When Blink asks about a time or date, answer in the same chat. For example, “same date but at 4:30 PM”.

## Manage tasks and deadlines

Choose **More → Upcoming** or ask “What’s due today?” to review upcoming work. Say **open my checklist** to open the local checklist file. You can also ask Blink to add, rename or cancel a task in chat.

Save an update with “Add a note to review lecture notes: Read chapters one and two.” After clicking a reminder, you can also say “Remember that I’m waiting for feedback.” Ask “What do you remember about review lecture notes?” to see its status, check-in, deadline and latest notes.

Ask “What should I focus on next?” for a recommendation with a reason. Say “Mark review lecture notes urgent” to raise its priority, or “Mark review lecture notes as normal priority” to clear that flag. Blink still considers the deadline when ranking it.

Click a reminder message to select its task. “I’ve finished it” completes the selected task and removes it from the active checklist. “I’ll do it” or “still working” keeps it open. Use **Snooze 10 min** when you need more time.

For an assignment, try “My report is due in 3 days. Check in with me in 2 hours.” Blink tracks the check-in and the deadline separately. Say “I finished writing” for a completed draft and “I submitted it” after the upload. For a deadline more than 30 minutes away, Blink reminds you 30 minutes before it and again when it’s due. Use **Set manually** in the reminder editor to enter the times yourself.

## Change Blink’s personality

Right-click the pet and choose **Customize pet**, or click its picture at the top of chat. Change the name, characteristic, personality, emoji preference, colour or size. The preview shows Blink’s eyes and a sample reply before you save.

| Personality | What you’ll see |
| --- | --- |
| Calm | Gentle smiles, slower blinks and quiet wording |
| Playful | Frequent smiles and winks, extra movement, emoji and kaomoji such as `(＾▽＾)` |
| Curious | An inquisitive gaze, follow-up questions and wide “aha” eyes when a task makes sense |
| Clever | Focused eyes and practical, to-the-point phrasing |
| Direct | A steady look and short replies |

You can also say “Could you be a little calmer?” or “Please switch to Curious and use fewer emojis.” **Emoji and kaomoji** can follow the personality, appear less often, appear more often or be turned off. Blink saves these choices for the next time you open it.

Try **Sleepy**, **Energetic** or **Gentle** to change the cadence and eye shape. Hover over Blink for a reaction or drag it to move it. Turn off animation effects in Windows for a still pet.

## Set the sound and browse chat

Right-click the pet and choose **Reminder sound** to preview and save a chime. **Windows notification banners** controls the chime and desktop alerts. Blink shows a small banner above the taskbar if Windows does not report showing its notification.

Close the chat to leave the pet on the desktop. Choose **Hide pet** to hide it while reminders continue. To bring it back, right-click Blink in the Windows notification area and choose **Show pet**.

In chat, choose **More** to browse previous date ranges. Click the range to choose a monthly, six-month or yearly view and set its starting day. Use **Older** and **Newer** for pages within the same range.

## Local AI, data and startup

For less familiar wording, you can run a local Ollama chat model. Install Ollama for Windows, run `ollama pull llama3.2:3b` once and leave Ollama running. The AI status in the reminder editor shows whether Blink can connect. Basic reminders and personality preferences work offline.

Blink keeps tasks and messages in `%LOCALAPPDATA%\ReminderDot\tasks.json` and updates the readable `Blink checklist.txt` beside it. If it finds a legacy `reminders.json`, Blink imports those reminders on first launch.

To run Blink automatically, place **Blink.exe** in the folder where you want to keep it. Right-click the pet and enable **Start when I sign in**. If you moved the executable, turn this option off and back on to update the path.
