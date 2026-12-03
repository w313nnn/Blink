using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

static class TaskCommands {
    const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    const string Polite = @"^(?:(?:can|could|would) you\s+)?(?:(?:please|pls|plz)\s+)?";
    const string TaskWord = @"(?:task|to-do|todo|reminder)";
    static readonly Regex NewTask = new Regex(Polite + @"(?:add|create|make|track)\s+(?:(?:a|an|the|new|a new)\s+)?(?:task|to-do|todo)(?:\s+(?:to|for|called|named)\s+|\s*[:\-]\s*|\s+)(?<title>.+)$", Options);
    static readonly Regex ToList = new Regex(Polite + @"(?:add|put)\s+(?<title>.+?)\s+(?:to|on)\s+(?:my|the)\s+(?:to-do|todo|task)\s*list$", Options);
    static readonly Regex Rename = new Regex(Polite + @"rename\s+(?<target>.+?)\s+to\s+(?<title>.+)$", Options);
    static readonly Regex Cancel = new Regex(Polite + @"(?:cancel|remove|delete)\s+(?<target>.+)$", Options);
    static readonly Regex NamedNote = new Regex(Polite + @"(?:add|save|log|record)\s+(?:a\s+)?(?:note|update)\s+(?:to|for|on)\s+(?<target>[^:]+):\s*(?<note>[\s\S]+)$",Options);
    static readonly Regex CurrentNote = new Regex(Polite + @"(?:remember\s+(?:that\s+|this\s*:\s*)?|(?:note|record)\s+that\s+)(?!\s*to\b)(?<note>[\s\S]+)$",Options);
    static readonly Regex Recall = new Regex(Polite + @"(?:what do you remember about|what(?:'s| is) the status of|where (?:are we|am i) with|show(?: me)? (?:the )?(?:notes|details) (?:for|on))\s+(?<target>.+)$",Options);
    static readonly Regex Prioritize = new Regex(Polite + @"mark\s+(?<target>.+?)\s+(?:as\s+)?(?<level>urgent|normal priority|not urgent)$",Options);

    static string Clean(string value) {
        return value.Trim().Trim('“','”','"').Trim();
    }
    public static string CaptureTitle(string request) {
        Match m = NewTask.Match(request);
        if (!m.Success) m = ToList.Match(request);
        return m.Success ? Clean(m.Groups["title"].Value) : null;
    }

    static string Key(string value) {
        return Regex.Replace(value,@"[^\p{L}\p{N}]+"," ").Trim();
    }
    static Intent Ask(string text) { return new Intent { Action="ask", Reply=text }; }
    static Intent ForTarget(Match command, bool renaming, TaskItem chosen) {
        string title = Clean(command.Groups["title"].Value);
        if (renaming && (title.Length == 0 || title.Length > 300))
            return Ask("What shorter title would you like to use?");
        return new Intent {Action=renaming ? "rename" : "cancel", Id=chosen.Id, Title=renaming ? title : null};
    }
    public static Intent ApplyToClarifiedTarget(string original, TaskItem chosen) {
        if (chosen == null) return null;
        if (IsRecall(original)) return RecallTask(chosen);
        if (chosen.Stage == "done") return null;
        var priority=Prioritize.Match(QuestionWords(original));
        if (priority.Success) return SetPriority(priority,chosen);
        var note=NamedNote.Match(original);
        if (!note.Success) note=CurrentNote.Match(original);
        if (note.Success) return RecordNote(note,chosen);
        Match rename = Rename.Match(original);
        if (rename.Success) return ForTarget(rename,true,chosen);
        Match cancel = Cancel.Match(original);
        return cancel.Success ? ForTarget(cancel,false,chosen) : null;
    }

    static List<TaskItem> FindTargets(string target, List<TaskItem> tasks, TaskItem selected,bool includeCompleted=false) {
        var active = tasks.Where(t => includeCompleted || t.Stage != "done").ToList();
        target = Clean(target);
        if (Regex.IsMatch(target,@"^(?:it|this|that)(?:\s+"+TaskWord+@")?$",Options)) {
            if (selected != null) return active.Where(t => t.Id == selected.Id).ToList();
            return active;
        }
        string exactKey = Key(target);
        var exact = active.Where(t => String.Equals(Key(t.Title),exactKey,StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count > 0) return exact;
        target = Regex.Replace(target,@"^(?:(?:the|my)\s+)?(?:"+TaskWord+@"\s+(?:(?:called|named|to|for)\s+)?)?","",Options);
        target = Regex.Replace(target,@"\s+"+TaskWord+"$","",Options);
        string key = Key(target);
        if (key.Length == 0) return new List<TaskItem>();
        exact = active.Where(t => String.Equals(Key(t.Title),key,StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count > 0) return exact;
        string phrase = " " + key + " ";
        return active.Where(t => (" " + Key(t.Title) + " ").IndexOf(phrase,StringComparison.OrdinalIgnoreCase) >= 0).ToList();
    }

    public static bool IsRecall(string request) { return Recall.IsMatch(QuestionWords(request)); }
    static string QuestionWords(string text) { return (text ?? "").Trim().TrimEnd('?','!','.'); }
    public static Intent ParseMemory(string text,List<TaskItem> tasks,TaskItem selected) {
        var request=(text ?? "").Trim();
        var query=Recall.Match(QuestionWords(request));
        var priority=Prioritize.Match(QuestionWords(request));
        var note=NamedNote.Match(request);
        if (!note.Success) note=CurrentNote.Match(request);
        if (!query.Success && !note.Success && !priority.Success) return null;
        string target=(query.Success ? query : priority.Success ? priority : note).Groups["target"].Value;
        var matches=FindTargets(target.Length==0 ? "this task" : target,tasks,selected,query.Success);
        if (matches.Count==0)
            return Ask(target.Length==0 ? "Which task should I save the note on? Add the task first or tell me its title." :
                "I couldn’t find a task matching “"+target.Trim()+"”. Which task do you mean?");
        if (matches.Count>1) {
            string titles=String.Join(", ",matches.Take(4).Select(t=>"“"+t.Title+"”"));
            return Ask("Which task do you mean? I found "+titles+".");
        }
        if (query.Success) return RecallTask(matches[0]);
        return priority.Success ? SetPriority(priority,matches[0]) : RecordNote(note,matches[0]);
    }
    static Intent RecordNote(Match match,TaskItem task) {
        string note=match.Groups["note"].Value.Trim();
        return new Intent {Action="record-note",Id=task.Id,NoteText=note};
    }
    static Intent SetPriority(Match match,TaskItem task) {
        return new Intent {Action="prioritize",Id=task.Id,Urgent=String.Equals(match.Groups["level"].Value,"urgent",StringComparison.OrdinalIgnoreCase)};
    }
    static Intent RecallTask(TaskItem task) {
        string status=task.Stage=="done" ? (task.Canceled ? "Canceled" : "Completed") :
            task.Stage=="draft ready" ? "Draft ready" : "Active";
        var lines=new List<string> { task.Title+" · "+status };
        if (task.Stage!="done") lines.Add(TaskPriorities.Describe(task,DateTime.UtcNow));
        if (task.Submission && task.Stage!="done") lines.Add("Submission pending");
        if (task.CheckUtc.HasValue) lines.Add("Next check-in "+task.CheckUtc.Value.ToLocalTime().ToString("ddd d MMM yyyy, h:mm tt"));
        if (task.DeadlineUtc.HasValue) lines.Add("Deadline "+task.DeadlineUtc.Value.ToLocalTime().ToString("ddd d MMM yyyy, h:mm tt"));
        if (!String.IsNullOrWhiteSpace(task.File)) lines.Add("File "+task.File);
        foreach(var note in task.Notes.Skip(Math.Max(0,task.Notes.Count-3)))
            lines.Add("• "+note.AtUtc.ToLocalTime().ToString("d MMM")+" · "+note.Text);
        return new Intent {Action="list",Reply=String.Join("\n",lines)};
    }

    public static Intent Parse(string request, List<TaskItem> tasks, TaskItem selected, bool hasTiming) {
        Match command = Rename.Match(request);
        bool renaming = command.Success;
        if (!renaming) command = Cancel.Match(request);
        if (command.Success) {
            string target = command.Groups["target"].Value;
            var matches = FindTargets(target,tasks,selected);
            if (matches.Count == 0) return Ask("I couldn’t find an active task matching “"+target+"”. What’s its title?");
            if (matches.Count > 1) {
                string choices = String.Join(", ",matches.Take(4).Select(t => "“"+t.Title+"”"));
                return Ask("Which task do you mean? I found "+choices+".");
            }
            return ForTarget(command,renaming,matches[0]);
        }
        string title = CaptureTitle(request);
        if (title == null || hasTiming) return null;
        if (title.Length == 0 || title.Length > 300) return Ask("What short title should I use for the task?");
        // A deadline or recurrence needs the timing parser, even when it used unfamiliar wording.
        if (Regex.IsMatch(title,@"\b(?:due|deadline|daily|weekly|monthly|every|tomorrow|tonight|today|next week|next month|at \d|by (?:\d|monday|tuesday|wednesday|thursday|friday|saturday|sunday)|\d{1,2}:\d{2})\b",Options))
            return null;
        return new Intent {Action="create", Title=title};
    }
}

enum TaskPriority { Overdue, Urgent, Soon, Normal }

static class TaskPriorities {
    public static TaskPriority For(TaskItem task,DateTime now) {
        if (task.DeadlineUtc<now) return TaskPriority.Overdue;
        if (task.Urgent || task.DeadlineUtc<=now.AddHours(1)) return TaskPriority.Urgent;
        return task.DeadlineUtc<=now.AddDays(1) ? TaskPriority.Soon : TaskPriority.Normal;
    }
    public static IEnumerable<TaskItem> Order(IEnumerable<TaskItem> tasks,DateTime now) {
        return tasks.OrderBy(t=>For(t,now)).ThenBy(t=>t.DeadlineUtc ?? t.CheckUtc ?? DateTime.MaxValue);
    }
    public static string Describe(TaskItem task,DateTime now) {
        switch(For(task,now)) {
            case TaskPriority.Overdue: return "Overdue because the deadline has passed.";
            case TaskPriority.Urgent: return task.Urgent ? "Urgent because you marked it urgent." : "Urgent because it’s due within an hour.";
            case TaskPriority.Soon: return "Due soon because the deadline is within 24 hours.";
            default: return "Normal priority.";
        }
    }
    public static string FocusReply(TaskItem task,DateTime now) {
        if (task==null) return "Your task list is clear.";
        string timing=task.DeadlineUtc.HasValue ? " Deadline "+task.DeadlineUtc.Value.ToLocalTime().ToString("ddd d MMM yyyy, h:mm tt")+"." :
            task.CheckUtc.HasValue ? " Next check-in "+task.CheckUtc.Value.ToLocalTime().ToString("ddd d MMM yyyy, h:mm tt")+"." : "";
        return "Start with “"+task.Title+"”. "+Describe(task,now)+timing;
    }
}
