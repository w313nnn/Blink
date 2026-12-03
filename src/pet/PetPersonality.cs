using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public sealed partial class PetProfile {
    public static readonly string[] EmojiChoices = { "By personality", "Less", "Off", "More" };
    string emojiChoice="By personality";
    public string EmojiChoice {
        get { return emojiChoice; }
        set { emojiChoice=EmojiChoices.Contains(value) ? value : "By personality"; }
    }

    bool HasTrait(string trait) { return String.Equals(Character,trait,StringComparison.OrdinalIgnoreCase); }

    public double AnimationLevel {
        get {
            double level=Personality=="Playful" ? 1.6 : Personality=="Curious" ? 1.0 :
                Personality=="Clever" ? .65 : .42;
            if (HasTrait("Energetic")) return level*1.2;
            if (HasTrait("Sleepy") || HasTrait("Gentle")) return level*.68;
            return level;
        }
    }

    public EyeExpression RestingExpression {
        get {
            if (HasTrait("Sleepy")) return EyeExpression.Exhausted;
            switch(Personality) {
                case "Playful": return EyeExpression.Happy;
                case "Curious": return EyeExpression.Curious;
                case "Clever": return EyeExpression.Focused;
                case "Direct": return EyeExpression.Neutral;
                default: return EyeExpression.SoftSmile;
            }
        }
    }

    public EyeExpression HoverExpression {
        get {
            switch(Personality) {
                case "Playful": return EyeExpression.Wink;
                case "Curious": return EyeExpression.Curious;
                case "Clever": case "Calm": return EyeExpression.SoftSmile;
                default: return EyeExpression.Happy;
            }
        }
    }

    public EyeExpression Reaction(EyeExpression expression) {
        if (expression==EyeExpression.Happy) {
            switch(Personality) {
                case "Playful": return EyeExpression.Wink;
                case "Curious": return EyeExpression.Realized;
                case "Clever": case "Calm": return EyeExpression.SoftSmile;
            }
        }
        if (expression==EyeExpression.Confused) {
            if (Personality=="Curious" || Personality=="Playful" || HasTrait("Curious")) return EyeExpression.Curious;
            if (Personality=="Calm" || Personality=="Clever") return EyeExpression.Focused;
        }
        return expression;
    }

    public string StyleResponse(string text,string eventKind) {
        if (String.IsNullOrWhiteSpace(text)) return text;
        if (Personality=="Curious") {
            if (eventKind=="ask" && !text.StartsWith("Let’s see.",StringComparison.Ordinal)) text="Let’s see. "+text;
            else if (eventKind=="create" || eventKind=="edit") text="Oh, I see. "+text;
        } else if (Personality=="Clever") {
            if (eventKind=="ask") text="Let’s pin that down. "+text;
            else if ((eventKind=="create" || eventKind=="edit") && text.StartsWith("Saved. ",StringComparison.Ordinal))
                text="Plan set. "+text.Substring(7);
        } else if (Personality=="Direct" && eventKind=="ack" && text=="Got it.") text="Noted.";

        bool milestone=eventKind=="done" || eventKind=="submitted";
        bool decorate=EmojiChoice=="More" || (Personality=="Playful" &&
            (EmojiChoice=="By personality" || (EmojiChoice=="Less" && milestone)));
        if (!decorate) return text;
        switch(eventKind) {
            case "done": return text+" (＾▽＾)";
            case "submitted": return text+" 🎉";
            case "ask": return text+" (・_・?)";
            case "working": case "draft": return text+" 🌱";
            case "ack": case "greeting": case "test": return text+" 😊";
            case "warning": case "deadline": return text+" ⏰";
            case "check-in": case "snooze": return text+" 👀";
            case "create": case "edit": case "preference": return text+" ✨";
            default: return text;
        }
    }

    const RegexOptions PreferenceOptions=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    const string EnglishRequest=@"(?:(?:please|(?:can|could|would)\s+you|i\s+(?:hope\s+(?:that\s+)?you(?:\s+can)?|(?:want|prefer|would like)\s+you\s+to)|i['’]d\s+(?:like|prefer)\s+you\s+to)\s+)*";
    const string ToneWords=@"calm(?:er)?|playful|curious|clever|direct";
    static readonly Regex EnglishTone=new Regex("^"+EnglishRequest+
        @"(?:(?:be|sound|act|become)\s+|i\s+(?:hope|wish)\s+(?:that\s+)?you\s+(?:are|were)\s+|(?:(?:switch|change|set)\s+(?:your\s+(?:personality|style)\s+)?to)\s+)(?:(?:a\s+bit|a\s+little|a|more)\s+)*(?<tone>"+ToneWords+@")(?:\s+(?:personality|tone|style))?$",PreferenceOptions);
    const string EmojiNoun=@"(?:emojis?|kaomojis?|emoticons?)";
    static readonly Regex EnglishEmoji=new Regex("^"+EnglishRequest+
        @"(?:(?<less>(?:use|add|send)\s+(?:a\s+little\s+)?(?:less|fewer)|reduce(?:\s+your)?(?:\s+use\s+of)?)|(?<off>(?:stop|avoid)\s+(?:using|adding)|(?:don't|do not)\s+(?:use|add)|(?:use|add)\s+no)|(?<more>(?:use|add|send)\s+more))\s+"+
        EmojiNoun+@"(?:\s+(?:in\s+(?:the\s+|your\s+)?(?:chat|replies)|use|usage))?$",PreferenceOptions);

    static string CanonicalTone(string tone) {
        return String.Equals(tone,"calmer",StringComparison.OrdinalIgnoreCase) ? "Calm" :
            Char.ToUpperInvariant(tone[0])+tone.Substring(1).ToLowerInvariant();
    }

    public bool TryChatPreference(string text,out string reply) {
        reply=null;
        string proposedTone=null, proposedEmoji=null;
        text=Regex.Replace((text??"").Trim(),@"^(?:(?:hey|hi)\s+)?"+Regex.Escape(Name??DefaultName)+@"(?:\s*[,:]\s*|\s+)","",PreferenceOptions);
        foreach(string fragment in Regex.Split(text,@"\s+(?:and(?:\s+then)?|also)\s+|,",PreferenceOptions)) {
            string clause=fragment.Trim().TrimEnd('!','?','.').TrimEnd();
            if (clause.Length==0 || Regex.IsMatch(clause,@"^(?:please|thanks|thank you)$",PreferenceOptions)) continue;
            Match match=EnglishTone.Match(clause);
            if (match.Success) { proposedTone=CanonicalTone(match.Groups["tone"].Value); continue; }
            match=EnglishEmoji.Match(clause);
            if (!match.Success) return false;
            proposedEmoji=match.Groups["off"].Success ? "Off" : match.Groups["less"].Success ? "Less" : "More";
        }
        if (proposedTone==null && proposedEmoji==null) return false;
        var changes=new List<string>();
        if (proposedTone!=null) { Personality=proposedTone; changes.Add("I’ll use my "+proposedTone.ToLowerInvariant()+" personality."); }
        if (proposedEmoji!=null) {
            EmojiChoice=proposedEmoji;
            changes.Add(proposedEmoji=="Off" ? "Emoji and kaomoji are off." :
                proposedEmoji=="Less" ? "I’ll use fewer emoji and kaomoji." : "I’ll use more emoji and kaomoji.");
        }
        reply=StyleResponse(String.Join(" ",changes),"preference");
        return true;
    }
}
