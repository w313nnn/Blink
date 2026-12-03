using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// WinForms NotifyIcon does not expose the Shell's per-notification sound flag.
sealed class ReminderTray : NativeWindow, IDisposable {
    const int CallbackMessage=0x8001;
    const uint Add=0, Modify=1, Remove=2;
    const uint MessageFlag=1, IconFlag=2, TipFlag=4, InfoFlag=16;
    const uint InfoIcon=1, NoSound=16;
    static readonly int TaskbarCreated=RegisterWindowMessage("TaskbarCreated");
    bool registered;
    string text="";
    Icon icon;
    public ContextMenuStrip Menu;
    public event Action Open, NotificationShown, NotificationClicked;

    public string Text {
        get { return text; }
        set { text=value; RefreshIcon(); }
    }
    public Icon Icon {
        get { return icon; }
        set { icon=value; RefreshIcon(); }
    }

    public void Show() {
        if(Handle==IntPtr.Zero) CreateHandle(new CreateParams());
        RefreshIcon();
    }
    void RefreshIcon() {
        if(Handle==IntPtr.Zero || icon==null) return;
        var data=NewData(MessageFlag|IconFlag|TipFlag);
        data.Callback=CallbackMessage;
        data.Icon=icon.Handle;
        data.Tip=text;
        if(registered && ShellNotifyIcon(Modify,ref data)) return;
        registered=ShellNotifyIcon(Add,ref data);
    }
    public bool ShowSilentNotification(string heading,string message) {
        if(!registered) RefreshIcon();
        if(!registered) return false;
        var data=NewData(InfoFlag);
        data.Title=heading.Length>63 ? heading.Substring(0,63) : heading;
        data.Info=message.Length>255 ? message.Substring(0,254)+"…" : message;
        data.InfoFlags=InfoIcon|NoSound;
        return ShellNotifyIcon(Modify,ref data);
    }
    protected override void WndProc(ref Message message) {
        if(TaskbarCreated!=0 && message.Msg==TaskbarCreated) {
            registered=false;
            RefreshIcon();
        } else if(message.Msg==CallbackMessage) {
            Action action=null;
            switch(message.LParam.ToInt32()) {
                case 0x0205:
                    if(Menu!=null) {
                        SetForegroundWindow(Handle);
                        Menu.Show(Cursor.Position);
                    }
                    break;
                case 0x0203: action=Open; break;
                case 0x0402: action=NotificationShown; break;
                case 0x0405: action=NotificationClicked; break;
            }
            if(action!=null) action();
            return;
        }
        base.WndProc(ref message);
    }
    public void Dispose() {
        if(Handle==IntPtr.Zero) return;
        if(registered) {
            var data=NewData(0);
            ShellNotifyIcon(Remove,ref data);
            registered=false;
        }
        DestroyHandle();
    }
    IconData NewData(uint flags) {
        return new IconData { Size=(uint)Marshal.SizeOf(typeof(IconData)), Window=Handle, Id=1,
            Flags=flags, Tip="", Info="", Title="" };
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct IconData {
        public uint Size;
        public IntPtr Window;
        public uint Id, Flags, Callback;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }
    [DllImport("shell32.dll",EntryPoint="Shell_NotifyIconW",CharSet=CharSet.Unicode)]
    static extern bool ShellNotifyIcon(uint operation,ref IconData data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
}
