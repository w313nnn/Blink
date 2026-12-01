using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

// The same palette supplies the pet coat and every conversation surface.
public sealed class PetTheme {
    public readonly Color Coat, Accent, Ink, Canvas, Incoming, Outgoing, Soft, Border, OnAccent;

    PetTheme(int coat, int accent, int ink) {
        Coat = Rgb(coat);
        Accent = Rgb(accent);
        Ink = Rgb(ink);
        Canvas = Tint(Coat, .91);
        Incoming = Tint(Coat, .66);
        Outgoing = Coat;
        Soft = Tint(Coat, .79);
        Border = Tint(Accent, .63);
        OnAccent = Color.White;
    }

    static Color Rgb(int hex) {
        return Color.FromArgb((hex >> 16) & 255, (hex >> 8) & 255, hex & 255);
    }
    static Color Tint(Color color, double white) {
        return Color.FromArgb((int)Math.Round(color.R + (255 - color.R) * white),
            (int)Math.Round(color.G + (255 - color.G) * white), (int)Math.Round(color.B + (255 - color.B) * white));
    }

    static readonly PetTheme Red = new PetTheme(0xF3A7A5, 0x923E45, 0x482326);
    static readonly PetTheme Orange = new PetTheme(0xF6BD91, 0x89461D, 0x492D1B);
    static readonly PetTheme Yellow = new PetTheme(0xF6D77E, 0x755413, 0x403216);
    static readonly PetTheme Green = new PetTheme(0xA6DBB4, 0x396A4C, 0x243D2F);
    static readonly PetTheme Blue = new PetTheme(0xA5C8F3, 0x365E94, 0x22364F);
    static readonly PetTheme Purple = new PetTheme(0xC9B4EF, 0x664595, 0x392949);

    public static PetTheme For(string name) {
        switch (name) {
            case "Red": return Red;
            case "Orange": return Orange;
            case "Yellow": return Yellow;
            case "Blue": case "Ocean": return Blue;
            case "Purple": case "Plum": return Purple;
            default: return Green;
        }
    }
}

public sealed class HistoryWindow {
    readonly DateTime firstOfMonth;
    readonly int months, startDay;
    public DateTime Start { get; private set; }
    public DateTime End { get; private set; }

    internal HistoryWindow(DateTime firstOfMonth, int months, int startDay) {
        this.firstOfMonth = firstOfMonth;
        this.months = months;
        this.startDay = startDay;
        Start = Boundary(firstOfMonth);
        End = Boundary(firstOfMonth.AddMonths(months));
    }
    DateTime Boundary(DateTime month) {
        int day = Math.Min(startDay,DateTime.DaysInMonth(month.Year,month.Month));
        return month.AddDays(day-1);
    }
    public HistoryWindow Shift(int periods) {
        // Move the anchor month first so a shorter February does not change March's start day.
        return new HistoryWindow(firstOfMonth.AddMonths(checked(periods*months)),months,startDay);
    }
}

public sealed partial class PetProfile {
    public const string DefaultName = "Blink";
    public static readonly string[] Personalities = { "Calm", "Playful", "Curious", "Clever", "Direct" };
    public static readonly string[] Appearances = { "Red", "Orange", "Yellow", "Green", "Blue", "Purple" };
    public static readonly string[] Sizes = { "Small", "Medium" };
    public static readonly string[] HistoryPeriods = { "Monthly", "6 months", "Yearly" };

    public string Name { get; set; }
    public string Character { get; set; }
    public string Personality { get; set; }
    public string Appearance { get; set; }
    public string SizeChoice { get; set; }
    string historyPeriod = "Monthly";
    int historyStartDay = 1;
    public string HistoryPeriod {
        get { return historyPeriod; }
        set { historyPeriod = HistoryPeriods.Contains(value) ? value : "Monthly"; }
    }
    public int HistoryStartDay {
        get { return historyStartDay; }
        set { historyStartDay = value >= 1 && value <= 31 ? value : 1; }
    }
    public int PetPixels {
        get { return SizeChoice == "Medium" ? 54 : 44; }
    }

    public PetProfile() {
        Name = DefaultName;
        Character = "Curious";
        Personality = "Calm";
        Appearance = "Green";
        SizeChoice = "Small";
    }
    public PetProfile Copy() { return (PetProfile)MemberwiseClone(); }

    public HistoryWindow HistoryAt(DateTime localDate) {
        if (localDate.Kind == DateTimeKind.Utc) localDate = localDate.ToLocalTime();
        int months = HistoryPeriod == "Yearly" ? 12 : HistoryPeriod == "6 months" ? 6 : 1;
        int month = 1 + (localDate.Month-1)/months*months;
        var anchor = new DateTime(localDate.Year,month,1,0,0,0,DateTimeKind.Local);
        var window = new HistoryWindow(anchor,months,HistoryStartDay);
        return localDate < window.Start ? window.Shift(-1) : window;
    }

    public PetTheme GetTheme() { return PetTheme.For(Appearance); }
    public Color GetColor() { return GetTheme().Coat; }
    public int BlinkIntervalMs {
        get {
            int interval = Personality=="Playful" ? 2400 : Personality=="Curious" ? 3600 : 5100;
            if (HasTrait("Sleepy") || HasTrait("Gentle")) return interval+900;
            if (HasTrait("Energetic")) return Math.Max(1700,interval-800);
            return interval;
        }
    }
    public int EyeHeight {
        get {
            if (HasTrait("Sleepy")) return 7;
            if (HasTrait("Gentle")) return 10;
            if (HasTrait("Energetic")) return 15;
            return 13;
        }
    }
    public string Greeting() {
        if (Personality == "Playful") return StyleResponse("Hi, I’m " + Name + "! What are we working on together?","greeting");
        if (Personality == "Curious") return StyleResponse("I’m " + Name + ". What’s on your mind?","greeting");
        if (Personality == "Clever") return StyleResponse("I’m " + Name + ". What should we plan first?","greeting");
        if (Personality == "Direct") return StyleResponse(Name + " here. Give me a task and a time.","greeting");
        return StyleResponse("I’m " + Name + ". What would you like me to remember?","greeting");
    }
    public string Voice(string kind, string title, string time, bool submission) {
        return StyleResponse(ReminderText(kind,title,time,submission),kind);
    }
    string ReminderText(string kind,string title,string time,bool submission) {
        if (kind == "test") {
            if (Personality == "Playful") return "Psst, it’s me! Can you text me back so I know this worked?";
            if (Personality == "Curious") return "I’m curious. Did the ten-second reminder reach you?";
            if (Personality == "Clever") return "The ten-second reminder is here. Did the alert show up?";
            if (Personality == "Direct") return "Ten seconds are up. Did you get my message?";
            return "It’s been ten seconds. Did my message reach you?";
        }
        if (kind == "check-in") {
            if (Personality == "Playful") return "Hey, how’s “" + title + "” coming along? Still working on it?";
            if (Personality == "Curious") return "How are you getting on with “" + title + "”? What’s left to do?";
            if (Personality == "Clever") return "Time to check “" + title + "”. What’s the next step?";
            if (Personality == "Direct") return "Checking in on “" + title + "”. How far did you get?";
            return "How’s “" + title + "” going? I said I’d check in with you.";
        }
        string due = title + (String.IsNullOrWhiteSpace(time) ? " is due." : " is due " + time + ".");
        if (Personality == "Direct") return due + (submission ? " Have you submitted it?" : " Is it done?");
        if (Personality == "Playful") return (kind == "warning" ? "A little heads-up! " : "Time check! ") + due + (submission ? " Did the upload go through?" : " How are you getting on?");
        if (Personality == "Curious") return due + (submission ? " I’m curious. Did the upload go through?" : " What’s left to do?");
        if (Personality == "Clever") return due + (submission ? " Have you submitted the final version?" : " Is there one more step to finish?");
        return due + (submission ? " Did you manage to submit it?" : " How’s it going?");
    }

    static string ProfilePath(string dir) { return Path.Combine(dir,"pet-profile.json"); }
    public static PetProfile Load(string dir) {
        string path = ProfilePath(dir);
        if (!File.Exists(path)) return new PetProfile();
        var serializer = new JavaScriptSerializer();
        var fields = serializer.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
        if (fields == null) throw new InvalidDataException("The pet profile is empty.");
        // A damaged optional preference should not stop the rest of an existing profile from loading.
        object value;
        if (fields.TryGetValue("HistoryStartDay",out value) && !(value is int)) fields.Remove("HistoryStartDay");
        if (fields.TryGetValue("HistoryPeriod",out value) && !(value is string)) fields.Remove("HistoryPeriod");
        if (fields.TryGetValue("EmojiChoice",out value) && !(value is string)) fields.Remove("EmojiChoice");
        var profile = serializer.ConvertToType<PetProfile>(fields);
        profile.Validate();
        return profile;
    }
    void Validate() {
        Name = (Name ?? "").Trim();
        Character = (Character ?? "").Trim();
        if (Name.Length < 1 || Name.Length > 32 || Name.Any(Char.IsControl))
            throw new ArgumentException("Enter a pet name between 1 and 32 characters on one line.");
        if (Character.Length > 160 || Character.Any(Char.IsControl))
            throw new ArgumentException("Describe the character in up to 160 characters on one line.");
        switch (Appearance) {
            case "Fern": Appearance = "Green"; break;
            case "Ocean": Appearance = "Blue"; break;
            case "Plum": Appearance = "Purple"; break;
        }
        if (!Personalities.Contains(Personality) || !Appearances.Contains(Appearance))
            throw new ArgumentException("Select a personality and appearance from the available choices.");
        if (!Sizes.Contains(SizeChoice)) throw new ArgumentException("Select a pet size from the available choices.");
    }
    public void Save(string dir) {
        Validate();
        Directory.CreateDirectory(dir);
        string path = ProfilePath(dir);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            var fields = new { Name, Character, Personality, EmojiChoice, Appearance, SizeChoice, HistoryPeriod, HistoryStartDay };
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(fields),new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        } finally {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
