using System;
using System.IO;
using System.Media;
using System.Windows.Forms;

sealed class ReminderChimes : IDisposable {
    static readonly string[] Names={"Soft Bell","Glass Bloom","Gentle Drop","Warm Mallet"};
    static readonly string[] Keys={"soft-bell","glass-bloom","gentle-drop","warm-mallet"};
    readonly string settingPath;
    SoundPlayer playing;
    int selected;

    public ReminderChimes(string dataDirectory) {
        settingPath=Path.Combine(dataDirectory,"reminder-chime.txt");
        try {
            if(File.Exists(settingPath))
                selected=Math.Max(0,Array.IndexOf(Keys,File.ReadAllText(settingPath).Trim()));
        } catch(IOException) { }
        catch(UnauthorizedAccessException) { }
    }

    public ToolStripMenuItem BuildMenu(Action<string> reportError) {
        var menu=new ToolStripMenuItem("Reminder sound");
        for(int i=0;i<Names.Length;i++) {
            int choice=i;
            menu.DropDownItems.Add(Names[i],null,(sender,args)=>{
                try {
                    Directory.CreateDirectory(Path.GetDirectoryName(settingPath));
                    File.WriteAllText(settingPath,Keys[choice]);
                    selected=choice;
                    Play();
                } catch(Exception error) { reportError(error.Message); }
            });
        }
        menu.DropDownOpening+=delegate {
            for(int i=0;i<Names.Length;i++)
                ((ToolStripMenuItem)menu.DropDownItems[i]).Checked=i==selected;
        };
        return menu;
    }

    public void Play() {
        Dispose();
        var stream=typeof(ReminderChimes).Assembly.GetManifestResourceStream("Blink.Chimes."+Keys[selected]+".wav");
        if(stream==null) return;
        try {
            playing=new SoundPlayer(stream);
            playing.Load();
            playing.Play();
        } catch(Exception) {
            Dispose();
        }
    }

    public void Dispose() {
        if(playing==null) return;
        playing.Stop();
        playing.Stream.Dispose();
        playing.Dispose();
        playing=null;
    }
}
