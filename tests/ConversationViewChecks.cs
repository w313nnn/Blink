using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class ConversationViewChecks {
    const BindingFlags Member=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Field<T>(ReminderDot dot,string name) where T:class {
        return (T)typeof(ReminderDot).GetField(name,Member).GetValue(dot);
    }
    static void Invoke(ReminderDot dot,string name,params object[] args) {
        typeof(ReminderDot).GetMethod(name,Member).Invoke(dot,args);
    }
    static void Check(bool condition,string reason) { if (!condition) throw new Exception(reason); }

    static void Reply(ReminderDot dot,string text) {
        Field<TextBox>(dot,"replyBox").Text=text;
        var sending=(Task)typeof(ReminderDot).GetMethod("SendThreadReply",Member).Invoke(dot,null);
        Check(sending.IsCompleted,"A reminder reply should work offline");
        sending.GetAwaiter().GetResult();
    }

    static void ClickReminder(ReminderDot dot,string text) {
        var bubble=Field<Panel>(dot,"messageThread").Controls.Cast<Control>()
            .Single(control=>control.GetType().Name=="MessageBubble" && control.Text==text);
        typeof(Control).GetMethod("OnClick",Member).Invoke(bubble,new object[]{EventArgs.Empty});
    }

    static void CheckCompletionReplies(string folder) {
        Directory.CreateDirectory(folder);
        var now=DateTime.UtcNow;
        var store=new TaskStore(Path.Combine(folder,"tasks.json"));
        var notes=new TaskItem { Title="Review notes", CheckUtc=now };
        var water=new TaskItem { Title="Drink water", CheckUtc=now };
        var report=new TaskItem { Title="Upload report", Submission=true, CheckUtc=now, DeadlineUtc=now.AddDays(1) };
        store.Save(notes); store.Save(water); store.Save(report);
        store.TakeDue(now);
        using(var dot=new ReminderDot(folder)) {
            dot.Show(); Invoke(dot,"OpenInbox",new object[]{null});
            ClickReminder(dot,"Reminder: Drink water");
            var live=Field<TaskStore>(dot,"store");
            Reply(dot,"I have completed Review notes");
            Check(live.FindActive(water.Id)!=null && live.FindActive(notes.Id)!=null,"A mismatched title cannot close either task");
            Reply(dot,"It's done?");
            Check(live.FindActive(water.Id)!=null && live.History.Last().Text.Contains("mark"),"An uncertain completion asks before closing the task");
            foreach(string pending in new[]{"Not done yet","I've only finished the first part","Thanks"}) {
                Reply(dot,pending);
                Check(live.FindActive(water.Id)!=null && live.Inbox.Any(n=>n.Id==water.Id && n.IsRead),
                    "An unfinished reply keeps the reminder available and marks it read");
            }
            Reply(dot,"I have complete my task");
            Check(live.FindActive(water.Id)==null && live.FindActive(notes.Id)!=null,"Only the selected reminder's task completes");
            Check(!File.ReadAllText(live.ChecklistPath).Contains(water.Title),"Completed task leaves the checklist");
            ClickReminder(dot,"Reminder: Review notes");
            Reply(dot,"Thank you, and I will do it");
            Check(live.FindActive(notes.Id)!=null,"A future intention keeps a regular task open");
            Reply(dot,"Yes, I've taken care of it");
            Check(live.FindActive(notes.Id)==null,"A paraphrase of completion closes the regular task");
            ClickReminder(dot,"Reminder: Upload report");
            Reply(dot,"Thank you, and I will upload it");
            Check(live.FindActive(report.Id)!=null,"A promise to upload keeps the submission open");
            Reply(dot,"Thanks, I completed it");
            Check(live.FindActive(report.Id)!=null && live.History.Last().Text.Contains("Did you submit"),"Completion alone asks about submission");
            Reply(dot,"Yes");
            Check(live.FindActive(report.Id)==null,"A confirmed upload completes the submission");
            Reply(dot,"Could you be more playful?");
            Check(PetProfile.Load(folder).Personality=="Playful","A chat request saves the personality");
            Reply(dot,"Remind me to stretch in 20 minutes");
            Check(live.History.Last().Text.Contains("Saved.") && live.History.Last().Text.Contains("✨"),"Playful style reaches ordinary offline chat replies");
            Reply(dot,"Please be calmer and use fewer emojis");
            var savedStyle=PetProfile.Load(folder);
            Check(savedStyle.Personality=="Calm" && savedStyle.EmojiChoice=="Less","Both preferences save in one chat request");
            Reply(dot,"Remind me to tidy my desk");
            string canonical=live.Question("__general").Context;
            Reply(dot,"Please switch to Curious");
            Check(live.Question("__general").Context==canonical,"A personality request preserves a pending question");
            Reply(dot,"in 20 minutes");
            Check(live.Items.Any(t=>t.Title=="tidy my desk" && t.CheckUtc.HasValue),"The user can answer after changing personality");
            Reply(dot,"Add a note to tidy my desk: Waiting for the storage box on Friday at 5 pm.");
            Reply(dot,"What do you remember about tidy my desk?");
            Check(live.History.Last().Text.Contains("Active") &&
                live.History.Last().Text.Contains("Waiting for the storage box on Friday at 5 pm."),
                "Assistant recalls status and the original progress note");
            var reopened=new TaskStore(Path.Combine(folder,"tasks.json"));
            Check(reopened.Items.Single(t=>t.Title=="tidy my desk").Notes.Count==1 &&
                File.ReadAllText(reopened.ChecklistPath).Contains("Waiting for the storage box"),"The note survives restart and appears on the checklist");
            Reply(dot,"What do you remember about Review notes?");
            Check(live.History.Last().Text.Contains("Completed"),"The assistant can recall completed tasks");
            Reply(dot,"Urgent: remind me to send the invoice in 25 minutes");
            var invoice=live.Items.Single(t=>t.Title=="send the invoice");
            Check(invoice.Urgent && live.History.Last().Text.Contains("Urgent because you marked it urgent"),
                "An urgent request saves priority and explains it in chat");
            Reply(dot,"What should I focus on next?");
            Check(live.History.Last().Text.Contains(invoice.Title) && live.History.Last().Text.Contains("Next check-in"),
                "The assistant explains which task comes first and includes its timing");
            Reply(dot,"Mark send the invoice as normal priority");
            Check(!live.Items.Single(t=>t.Id==invoice.Id).Urgent,"The user can clear the urgent flag without changing the reminder");
            Reply(dot,"Cancel send the invoice");
            Reply(dot,"Show me the notes for send the invoice");
            Check(live.History.Last().Text.Contains("Canceled"),"The assistant recalls a cancellation as its own outcome");
            dot.Close();
        }
    }

    static readonly string[] BubbleSamples = {
        "yes", "Got it.", "Got it.", "yes",
        "Please remind me to review the entire assignment and check all the references before I submit the final report tomorrow afternoon.",
        "Saved.\r\nSee you then."
    };
    static void CheckBubbles(Panel view) {
        var bubbles=view.Controls.Cast<Control>().Where(c=>c.GetType().Name=="MessageBubble")
            .OrderBy(c=>c.TabIndex).ToList();
        var samples=bubbles.Skip(bubbles.Count-BubbleSamples.Length).ToArray();
        Check(samples.Select(c=>c.Text).SequenceEqual(BubbleSamples),"The recent user and pet messages should be visible");
        for (int i=0;i<4;i++) {
            var bubble=samples[i];
            int ink=TextRenderer.MeasureText(bubble.Text,bubble.Font,new Size(Int32.MaxValue,Int32.MaxValue),
                TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding).Width;
            int content=bubble.ClientSize.Width-bubble.Padding.Horizontal;
            Check(bubble.Padding.Left>0 && bubble.Padding.Right>0 && content>=ink-1 &&
                content<=ink+bubble.Font.Height,"Excess width or clipped text for “"+bubble.Text+"”: "+bubble.Width+" pixels");
        }
        Check(samples[0].Width<samples[2].Width && samples[1].Width>samples[3].Width &&
            samples[0].Width==samples[3].Width && samples[1].Width==samples[2].Width,
            "Both sides should size a short reply to its own text");
        Check(samples[1].Left<view.ClientSize.Width/4 && samples[1].Left==samples[3].Left &&
            samples[3].Left==samples[5].Left && samples[0].Right>view.ClientSize.Width*3/4 &&
            samples[0].Right==samples[2].Right && samples[2].Right==samples[4].Right,
            "Pet messages should share a left edge and user messages should share a right edge");
        for (int i=4;i<samples.Length;i++) {
            var bubble=samples[i];
            var content=new Size(bubble.ClientSize.Width-bubble.Padding.Horizontal,Int32.MaxValue);
            int textHeight=TextRenderer.MeasureText(bubble.Text,bubble.Font,content,
                TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Height;
            Check(bubble.Left>=0 && bubble.Right<=view.ClientSize.Width &&
                bubble.Height>samples[0].Height && bubble.ClientSize.Height-bubble.Padding.Vertical>=textHeight,
                "Long and multiline text must fit inside the wrapped bubble");
        }
    }
    [STAThread] static void Main(string[] args) {
        string folder=Path.Combine(args.Length==0?Path.GetTempPath():args[0],"chat-view-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        // This scroll test needs all 44 recent messages in a single period, even just after midnight on the first.
        new PetProfile { HistoryStartDay=DateTime.Today.Day<=15 ? 16 : 1 }.Save(folder);
        var seed=new TaskStore.SavedData();
        seed.Items.Add(new TaskItem { Id="notes",Title="Lecture notes" });
        for (int i=0;i<44;i++) seed.History.Add(new ChatEntry {
            MessageId="exchange-"+(i/2),TaskId="notes",FromPet=i%2==1,
            Text=i>=44-BubbleSamples.Length ? BubbleSamples[i-(44-BubbleSamples.Length)] : "Message "+i,
            AtUtc=DateTime.UtcNow.AddMinutes(i-44)
        });
        File.WriteAllText(Path.Combine(folder,"tasks.json"),new JavaScriptSerializer().Serialize(seed));
        Application.EnableVisualStyles();
        using (var dot=new ReminderDot(folder)) {
            dot.Show(); Invoke(dot,"OpenInbox",new object[]{null});
            var view=Field<Panel>(dot,"messageThread");

            var reply=Field<TextBox>(dot,"replyBox");
            var close=Field<Button>(dot,"closeChat");
            CheckBubbles(view);
            view.AutoScrollPosition=new Point(0,800);
            var scroll=view.AutoScrollPosition;
            var controls=view.Controls.Cast<Control>().ToArray();
            Check(scroll.Y<0 && controls.Length>10,"History should be scrollable");
            Invoke(dot,"RenderNotice");
            Check(controls.SequenceEqual(view.Controls.Cast<Control>()) && controls.All(c=>!c.IsDisposed),"A status refresh replaced message controls");
            Check(view.AutoScrollPosition==scroll,"A status refresh moved the reader");
            var anchor=view.Controls.Cast<Control>().Where(c=>c.GetType().Name=="MessageBubble" && c.Top>=0).OrderBy(c=>c.Top).First();
            int top=anchor.Top;
            reply.Text="My draft"; Invoke(dot,"ShowUpcoming");
            Check(!anchor.IsDisposed && Math.Abs(anchor.Top-top)<=2,"New messages moved "+anchor.Text+" from "+top+" to "+anchor.Top);
            Check(reply.Text=="My draft","Refreshing messages discarded the draft");
            close.PerformClick(); Invoke(dot,"OpenInbox",new object[]{null});
            Check(reply.Text=="My draft","Reopening discarded the draft");
            dot.Close();
        }
        CheckCompletionReplies(Path.Combine(folder,"completion"));
        Console.WriteLine("Bubble sizing, alignment, wrapping, scroll anchors and per-thread drafts passed");
        Console.WriteLine("Targeted reminder replies, checklist completion and submission confirmation passed");
    }
}
