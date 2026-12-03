using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

sealed class ConversationPopover : Form {
    public event Action MonitorScaleChanged;
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    public int MonitorDpi(int fallback) {
        if (IsHandleCreated) try { var dpi = GetDpiForWindow(Handle); if (dpi>0) return (int)dpi; }
        catch (EntryPointNotFoundException) { }
        return fallback;
    }
    public ConversationPopover() {
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,true);
    }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(BackColor);
        base.OnPaint(e);
    }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int round = 2;
        DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));
    }
    protected override void WndProc(ref Message m) {
        base.WndProc(ref m);
        if (m.Msg == 0x02e0 && MonitorScaleChanged != null && !IsDisposed && !Disposing)
            BeginInvoke((Action)(() => { if (!IsDisposed && !Disposing && MonitorScaleChanged != null) MonitorScaleChanged(); }));
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
}

// A reminder banner must leave the current application and unread state alone.
sealed class ReminderBanner : Form {
    public ReminderBanner(string heading,string message,Color background,Color foreground,Rectangle area,Action open) {
        FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false; BackColor=background; ForeColor=foreground;
        AutoScaleMode=AutoScaleMode.None;
        float scale;
        using(var g=CreateGraphics()) scale=g.DpiX/96f;
        ClientSize=new Size(Math.Min(area.Width,(int)(310*scale)),(int)(96*scale));
        Location=new Point(Math.Max(area.Left,area.Right-Width-12),Math.Max(area.Top,area.Bottom-Height-12));
        var name=new Label {Text=heading,Dock=DockStyle.Top,Height=(int)(28*scale),AutoEllipsis=true,UseMnemonic=false};
        var body=new Label {Text=message,Dock=DockStyle.Fill,AutoEllipsis=true,UseMnemonic=false};
        Padding=new Padding((int)(12*scale)); Controls.Add(body); Controls.Add(name);
        Cursor=Cursors.Hand; AccessibleName=heading+" reminder";
        EventHandler click=(sender,args)=>open();
        Click+=click; name.Click+=click; body.Click+=click;
        ReminderDot.RoundControl(this);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p=base.CreateParams; p.ExStyle|=0x08000000|0x80|0x08; return p; } }
}

class ReminderDot : Form {
    static readonly float panelScale = ReadPanelScale();
    static readonly Dictionary<string,Font> fonts = new Dictionary<string,Font>();
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    static float ReadPanelScale() {
        try { uint dpi = GetDpiForSystem(); if (dpi != 0) return dpi / 96F; }
        catch(EntryPointNotFoundException) { }
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96F;
    }
    static int Px(int logical) { return (int)Math.Round(logical*panelScale); }
    static Size PanelSize(int w,int h) { return new Size(Px(w),Px(h)); }
    static void BoundsInUnits(Control c,int x,int y,int w,int h) {
        c.SetBounds(Px(x),Px(y),Px(x+w)-Px(x),Px(y+h)-Px(y));
    }
    static Font UiFont(float size,FontStyle style = FontStyle.Regular,int dpi = 0) {
        string key = size.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + style + ":" + dpi;
        Font font;
        if (!fonts.TryGetValue(key,out font)) {
            font = dpi == 0 ? new Font("Segoe UI",size,style) : new Font("Segoe UI",size*dpi/72f,style,GraphicsUnit.Pixel);
            fonts.Add(key,font);
        }
        return font;
    }
    static void WithPanelDpi(Action operation,bool perMonitor = false) {
        IntPtr old = IntPtr.Zero;
        try { old = SetThreadDpiAwarenessContext(new IntPtr(perMonitor ? -4 : -2)); }
        catch (EntryPointNotFoundException) { }
        try { operation(); }
        finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
    }
    PetTheme theme;
    readonly TaskStore store;
    readonly string dataDirectory;
    PetProfile profile;
    readonly Form editor = new ConversationPopover();
    readonly ConversationPopover notice = new ConversationPopover();
    readonly RoundedButton avatar = new RoundedButton();
    readonly Panel composer = new RoundedPanel();
    readonly Panel chatRule = new Panel();
    readonly RichTextBox conversation = new RichTextBox();
    readonly TextBox input = new TextBox();
    readonly ListBox tasks = new ListBox();
    readonly Label model = new Label();
    Label taskHeading, petName, noticeName;
    sealed class ThreadPanel : Panel { public ThreadPanel() { DoubleBuffered=true; } }
    readonly Panel messageThread = new ThreadPanel();
    ConversationMotion editorMotion, chatMotion;
    readonly TextBox replyBox = new TextBox();
    readonly Dictionary<string,string> drafts = new Dictionary<string,string>();
    string composingFor;
    readonly Label messageStatus = new Label();
    readonly Label emptyHistory = new Label();
    Button previousPeriod, historyRange, nextPeriod, olderMessages, newerMessages;
    readonly Label conversationCaption = new Label { Text="Messages", AutoEllipsis=true, UseMnemonic=false, TextAlign=ContentAlignment.MiddleLeft };
    readonly List<Nudge> outstanding = new List<Nudge>();
    readonly Timer timer = new Timer();
    readonly Timer blink = new Timer();
    readonly System.Diagnostics.Stopwatch petClock = new System.Diagnostics.Stopwatch();
    PetSurface petSurface;
    long nextPetSurfaceAttempt;
    long nextMotionPreferenceCheck, lastAvatarFrame;
    bool animatePet=true;
    double petBlinkPhase=-1;
    Size petRegionSize;
    bool petRegionWaiting;
    bool holdingPet, draggingPet;
    EyeExpression responseExpression;
    DateTime expressionUntil;
    readonly ReminderTray tray = new ReminderTray();
    readonly ReminderChimes chimes;
    Icon trayIcon, waitingIcon;
    ToolStripMenuItem banners;
    Button send, finish, sendReply, messagesButton, acknowledge, snoozeReply, closeChat, upcoming, newReminder;
    readonly ToolTip hints = new ToolTip();
    string focusId;
    bool refreshing, busy, quitting, urgent, petHidden, eyesClosed, hovering, rebuilding, replying;
    string notifiedMessageId;
    readonly Timer alertTimer=new Timer();
    ReminderBanner alertBanner;
    string alertText;
    void CloseAlert() {
        alertTimer.Stop();
        if(alertBanner!=null) { alertBanner.Dispose(); alertBanner=null; }
    }
    void AlertTick(object sender,EventArgs args) {
        alertTimer.Stop();
        if(alertBanner!=null || !banners.Checked) { CloseAlert(); return; }
        alertBanner=new ReminderBanner(profile.Name,alertText,theme.Soft,notice.ForeColor,
            Screen.FromControl(this).WorkingArea,()=>OpenInbox(notifiedMessageId));
        alertBanner.Show();
        alertTimer.Interval=9000; alertTimer.Start();
    }
    const string GlobalChat = "__general";
    DateTime nextPoll = DateTime.MinValue;

    static string DataDirectory() {
        var dir = Environment.GetEnvironmentVariable("BLINK_DATA_DIR");
        return String.IsNullOrWhiteSpace(dir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReminderDot")
            : Path.GetFullPath(dir);
    }

    [STAThread] public static void Main() {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try {
            string dir = DataDirectory();
            string instance = @"Local\ReminderDot.v1";
            if (!String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BLINK_DATA_DIR"))) {
                using (var hash = SHA256.Create())
                    instance += BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(dir.ToUpperInvariant()))).Substring(0, 32);
            }
            bool first;
            using (var mutex = new System.Threading.Mutex(true, instance, out first)) {
                if (!first) { MessageBox.Show("Blink is already running. Click its dot on the desktop.", "Blink"); return; }
                Application.Run(new ReminderDot(dir));
            }
        } catch (Exception e) { MessageBox.Show(e.Message, "Blink could not start"); }
    }

    public ReminderDot(string dir) {
        dataDirectory = dir;
        chimes=new ReminderChimes(dataDirectory);
        bool profileUnavailable = false;
        try { profile = PetProfile.Load(dir); }
        catch (Exception) {
            // A cosmetic setting must never prevent the reminder scheduler from starting.
            profile = new PetProfile(); profileUnavailable = true;
        }
        theme = profile.GetTheme();
        store = new TaskStore(Path.Combine(dir, "tasks.json"));
        Text = "Blink dot"; AccessibleName = Text; AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(profile.PetPixels,profile.PetPixels); StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        var area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - 22, area.Bottom - Height - 22);
        BuildDotMenu();
        WithPanelDpi(() => { BuildEditor(); var handle=editor.Handle; });
        WithPanelDpi(() => { BuildNotice(); var handle=notice.Handle; },true);
        notice.MonitorScaleChanged += RenderNotice;
        ApplyProfile(); SyncInbox();
        if (profileUnavailable) Say("I couldn’t load your pet settings, so I’m using the default appearance. You can save new settings in Customize pet.");
        RefreshTasks(null);
        MouseEnter += delegate { hovering = true; PaintPetFrame(); };
        MouseLeave += delegate { hovering = false; PaintPetFrame(); };
        blink.Interval = 30;
        blink.Tick += delegate { PaintPetFrame(); };
        VisibleChanged += delegate {
            if (Visible && !quitting) { petClock.Start(); blink.Start(); RefreshPet(); }
            else { blink.Stop(); petClock.Stop(); ReleasePetSurface(); }
        };
        Point down = Point.Empty, origin = Point.Empty; bool moved = false;
        MouseDown += (s,e) => {
            if (e.Button != MouseButtons.Left) return;
            down = PointToScreen(e.Location); origin = Location; moved = false;
            Capture = true; holdingPet = true; PaintPetFrame();
        };
        MouseCaptureChanged += delegate {
            if (Capture || !holdingPet) return;
            holdingPet = draggingPet = false;
            hovering = ClientRectangle.Contains(PointToClient(Cursor.Position));
            PaintPetFrame();
        };
        MouseMove += (s,e) => {
            if (e.Button != MouseButtons.Left || !holdingPet || !Capture) return;
            Point pointer = PointToScreen(e.Location);
            int dx = pointer.X - down.X, dy = pointer.Y - down.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 4) moved = draggingPet = true;
            if (moved) {
                var bounds = Screen.FromPoint(Cursor.Position).WorkingArea;
                Point where = Clamp(new Point(origin.X + dx,origin.Y + dy), bounds, Size);
                if (where != Location) {
                    Location = where;
                    if (editor.Visible) Place(editor);
                    if (notice.Visible) Place(notice);
                }
            }
        };
        MouseUp += (s,e) => {
            if (e.Button != MouseButtons.Left || !holdingPet) return;
            holdingPet = draggingPet = false;
            Capture = false;
            hovering = ClientRectangle.Contains(e.Location);
            PaintPetFrame();
            if (!moved) {
                if (notice.Visible) notice.Hide();
                else OpenInbox();
            }
        };
        Shown += async delegate {
            RefreshPet();
            await CheckModel();
        };
        timer.Interval = 750; timer.Tick += delegate { Poll(); }; timer.Start();
        FormClosed += delegate {
            quitting = true; CloseAlert(); alertTimer.Dispose(); timer.Dispose(); blink.Dispose(); ReleasePetSurface(); tray.Dispose(); chimes.Dispose();
            if (trayIcon != null) trayIcon.Dispose(); if (waitingIcon != null) waitingIcon.Dispose();
            chatMotion.Dispose(); editorMotion.Dispose(); notice.Dispose(); editor.Dispose(); hints.Dispose();
            foreach (var font in fonts.Values) font.Dispose();
            fonts.Clear();
        };
    }

    protected override CreateParams CreateParams {
        get { var p = base.CreateParams; p.ExStyle |= 0x80000; return p; } // WS_EX_LAYERED
    }
    protected override void OnPaint(PaintEventArgs e) {
        if (profile==null) return;
        if (petClock.ElapsedMilliseconds>=nextPetSurfaceAttempt) {
            PetArtwork.Draw(e.Graphics,ClientRectangle,profile.GetColor(),urgent,hovering,eyesClosed,busy,profile.EyeHeight,DesktopExpression());
            return;
        }
        // During graphics-resource pressure, paint with stock brushes and no frame allocation.
        int size=ClientSize.Width;
        e.Graphics.FillEllipse(Brushes.DarkSlateGray,0,0,size-1,size-1);
        e.Graphics.FillEllipse(Brushes.Honeydew,size*.28f,size*.35f,size*.12f,size*.25f);
        e.Graphics.FillEllipse(Brushes.Honeydew,size*.57f,size*.35f,size*.12f,size*.25f);
        if (urgent) e.Graphics.FillEllipse(Brushes.Crimson,size*.70f,0,size*.28f,size*.28f);
    }
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [StructLayout(LayoutKind.Sequential)] struct DpiRect { public int Left, Top, Right, Bottom; }

    // Only the layered sprite needs monitor-specific physical pixel coordinates.
    protected override void CreateHandle() {
        IntPtr previous=IntPtr.Zero;
        try {
            try { previous=SetThreadDpiAwarenessContext(new IntPtr(-4)); }
            catch(EntryPointNotFoundException) { }
            base.CreateHandle();
        } finally { if(previous!=IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }
    int PetSizeForDpi(int dpi) { return Math.Max(1,(profile.PetPixels*dpi+48)/96); }
    int CurrentPetPixels() {
        if (!IsHandleCreated) return profile.PetPixels;
        try {
            uint dpi=GetDpiForWindow(Handle);
            if (dpi>0) return PetSizeForDpi((int)dpi);
        } catch(EntryPointNotFoundException) { }
        using(var g=CreateGraphics()) return PetSizeForDpi((int)Math.Round(g.DpiX));
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg==0x02E0 && profile!=null) { // WM_DPICHANGED
            int size=PetSizeForDpi(m.WParam.ToInt32() & 0xffff);
            var bounds=(DpiRect)Marshal.PtrToStructure(m.LParam,typeof(DpiRect));
            SetBounds(bounds.Left,bounds.Top,size,size);
            RefreshPet();
            if (notice.Visible) Place(notice);
            if (editor.Visible) Place(editor);
            m.Result=IntPtr.Zero; return;
        }
        base.WndProc(ref m);
    }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        if (profile!=null) {
            int size=CurrentPetPixels();
            ClientSize=new Size(size,size);
        }
    }
    protected override void OnHandleDestroyed(EventArgs e) {
        ReleasePetSurface();
        base.OnHandleDestroyed(e);
    }
    void ReleasePetSurface() {
        if (petSurface==null) return;
        petSurface.Dispose(); petSurface=null;
    }
    void RefreshPet() {
        if (!avatar.IsDisposed && avatar.Visible) avatar.Invalidate();
        PaintPetFrame();
    }
    EyeExpression CurrentExpression() {
        if (responseExpression != EyeExpression.Neutral && DateTime.UtcNow < expressionUntil) return profile.Reaction(responseExpression);
        return urgent ? profile.Reaction(EyeExpression.Confused) : profile.RestingExpression;
    }
    EyeExpression DesktopExpression() {
        if (holdingPet) return EyeExpression.Surprised;
        if (hovering) return profile.HoverExpression;
        return CurrentExpression();
    }
    void SetExpression(EyeExpression expression) {
        responseExpression = expression;
        expressionUntil = DateTime.UtcNow.AddSeconds(3);
        RefreshPet();
    }
    void PaintPetFrame() {
        if (!IsHandleCreated || !Visible || profile==null || IsDisposed || ClientSize.Width<1) return;
        long elapsed=petClock.ElapsedMilliseconds;
        if (elapsed<nextPetSurfaceAttempt) return;
        if (elapsed>=nextMotionPreferenceCheck) {
            bool allowed=ConversationMotion.WindowsAnimationsEnabled();
            if (animatePet!=allowed && avatar.Visible) avatar.Invalidate();
            animatePet=allowed;
            nextMotionPreferenceCheck=elapsed+2000;
        }
        if (animatePet && avatar.Visible && elapsed-lastAvatarFrame>=65) {
            avatar.Invalidate();
            lastAvatarFrame=elapsed;
        }
        int pixels=ClientSize.Width;
        try {
            if (petSurface==null || petSurface.Pixels!=pixels) {
                ReleasePetSurface(); petSurface=new PetSurface(pixels);
            }
            petBlinkPhase=animatePet ? (elapsed % (profile.BlinkIntervalMs+240) - profile.BlinkIntervalMs)/240.0 : -1;
            int interval = !animatePet ? 100 : (holdingPet || hovering || petBlinkPhase > -.5 ? 15 : 30);
            if (blink.Interval != interval) blink.Interval = interval;
            eyesClosed=petBlinkPhase>.3 && petBlinkPhase<.7;
            if (petSurface.Present(Handle,profile.GetColor(),urgent,hovering,draggingPet,busy,profile.EyeHeight,
                elapsed/1000.0,petBlinkPhase,DesktopExpression(),animatePet ? profile.AnimationLevel : 0)) return;
        } catch (System.ComponentModel.Win32Exception) {
            // A native bitmap or device context may be unavailable until Windows frees resources.
        } catch (ExternalException) {
            // Windows may temporarily be unable to provide a presentation bitmap.
        } catch (OutOfMemoryException) {
            // GDI+ also reports an exhausted image or DC allocation with this exception.
        }
        ReleasePetSurface(); nextPetSurfaceAttempt=elapsed+5000;
        Invalidate();
    }
    void BuildDotMenu() {
        var menu = new ContextMenuStrip();
        RoundControl(menu);
        menu.Items.Add("Open Blink",null,(s,e) => OpenInbox());
        menu.Items.Add("Show pending reminders",null,(s,e) => OpenInbox(outstanding.Count==0 ? null : outstanding[0].MessageId));
        menu.Items.Add("Open checklist file",null,(s,e) => {
            string error;
            if (!TryOpenChecklist(out error)) ShowChatDialog(Visible ? this : null,"Blink checklist",error,theme);
        });
        banners = new ToolStripMenuItem("Windows notification banners");
        string bannerFile = Path.Combine(dataDirectory,"notification-banners.disabled");
        banners.Checked = !File.Exists(bannerFile);
        banners.Click += delegate {
            try {
                if (!banners.Checked) File.Delete(bannerFile);
                else { Directory.CreateDirectory(dataDirectory); File.WriteAllText(bannerFile,"disabled"); }
                banners.Checked = !banners.Checked;
            } catch (Exception e) { ShowEditor(); Say("I couldn’t save the notification setting. " + e.Message); }
        };
        menu.Items.Add(banners);
        var soundMenu=chimes.BuildMenu(error=>{ ShowEditor(); Say("I couldn’t save the reminder sound. "+error); });
        RoundControl(soundMenu.DropDown);
        menu.Items.Add(soundMenu);
        menu.Items.Add("Customize pet",null,(s,e) => Customize());
        var toggle = new ToolStripMenuItem("Hide pet");
        toggle.Click += delegate { TogglePet(); };
        menu.Items.Add(toggle);
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        var startup = new ToolStripMenuItem("Start when I sign in");
        menu.Items.Add(startup);
        menu.Opening += delegate { try { using (var key = Registry.CurrentUser.OpenSubKey(runKey)) startup.Checked = key != null && key.GetValue("ReminderDot") != null; } catch { startup.Enabled = false; } };
        startup.Click += delegate { try { using(var key = Registry.CurrentUser.CreateSubKey(runKey)) {
            if (startup.Checked) key.DeleteValue("ReminderDot",false);
            else key.SetValue("ReminderDot","\"" + Application.ExecutablePath + "\" --background");
        }} catch(Exception e) { ShowChatDialog(Visible ? this : null,"Blink",e.Message,theme); } };
        menu.Items.Add("Quit Blink",null,(s,e) => { quitting = true; Close(); });
        ContextMenuStrip = menu;
        menu.Opening += delegate { toggle.Text = petHidden ? "Show pet" : "Hide pet"; };
        tray.Text = "Blink · desktop reminders"; tray.Menu = menu;
        tray.Open += delegate { OpenInbox(); };
        alertTimer.Tick+=AlertTick;
        tray.NotificationShown+=delegate { CloseAlert(); };
        tray.NotificationClicked += delegate { OpenInbox(notifiedMessageId); };
        tray.Show();
    }
    void TogglePet() {
        if (petHidden) { petHidden = false; Show(); RefreshPet(); return; }
        petHidden = true; notice.Hide(); editor.Hide(); Hide();
    }
    void OpenInbox(string messageId = null) {
        CloseAlert();
        if (petHidden) TogglePet();
        editor.Hide();
        openingInbox=true;
        try {
            string preferred=messageId;
            if (messageId!=null) {
                var pending=outstanding.FirstOrDefault(n=>n.MessageId==messageId);
                var entry=historySnapshot.LastOrDefault(h=>h.MessageId==messageId);
                DateTime? sent=pending!=null ? (DateTime?)pending.SentUtc : entry==null ? null : (DateTime?)entry.AtUtc;
                if (sent.HasValue) {
                    var target=profile.HistoryAt(sent.Value.ToLocalTime());
                    browsingDate=target.Start==profile.HistoryAt(DateTime.Now).Start ? (DateTime?)null : target.Start;
                    locateMessage=messageId;
                }
            } else if (!browsingDate.HasValue && historyPage==0 && replyBox.TextLength==0) {
                var window=profile.HistoryAt(DateTime.Now);
                var pending=outstanding.FirstOrDefault(n=>{var t=n.SentUtc.ToLocalTime(); return t>=window.Start && t<window.End;});
                if(pending!=null) preferred=pending.MessageId;
            }
            SyncInbox(preferred);
        }
        finally { openingInbox=false; }
        WithPanelDpi(() => { Place(notice); if (!notice.Visible) { notice.Show(); RepaintConversation(); } },true);
        notice.Activate(); if (replyBox.Enabled) replyBox.Focus();
    }
    void ApplyProfile() {
        theme = profile.GetTheme();
        renderedTheme=null;
        ApplyTheme(editor,theme); ApplyTheme(notice,theme);
        ApplyMenuTheme(ContextMenuStrip,theme);
        ApplyMenuTheme(tasks.ContextMenuStrip,theme);
        int start=conversation.SelectionStart, length=conversation.SelectionLength;
        conversation.SelectAll(); conversation.SelectionColor=theme.Ink;
        conversation.Select(Math.Min(start,conversation.TextLength),Math.Min(length,conversation.TextLength-Math.Min(start,conversation.TextLength)));
        var anchor = new Point(Right,Bottom);
        var area = Screen.FromControl(this).WorkingArea;
        int size = CurrentPetPixels();
        ClientSize = new Size(size,size);
        Location = Clamp(new Point(anchor.X - Width,anchor.Y - Height),area,Size);
        var oldIcon = trayIcon; var oldWaiting = waitingIcon;
        trayIcon = PetArtwork.TrayIcon(profile.GetColor(),false);
        waitingIcon = PetArtwork.TrayIcon(profile.GetColor(),true);
        tray.Icon = urgent ? waitingIcon : trayIcon;
        if (oldIcon != null) oldIcon.Dispose(); if (oldWaiting != null) oldWaiting.Dispose();
        petName.Text = profile.Name; noticeName.Text = profile.Name;
        hints.SetToolTip(petName,profile.Name); hints.SetToolTip(noticeName,profile.Name);
        hints.SetToolTip(this,profile.Name + " · click to talk, drag to move");
        UpdateBadge(true);

        if (editor.Visible) Place(editor);
        if (notice.Visible) Place(notice);
        RefreshPet();
        if (notice.Visible) RenderNotice();
    }

    void ApplyTheme(Control control,PetTheme colors) {
        var button = control as Button;
        if (button != null) {
            bool primary = button.Tag is bool && (bool)button.Tag;
            button.BackColor = primary ? colors.Accent : colors.Soft;
            button.ForeColor = primary ? colors.OnAccent : colors.Ink;
            button.FlatAppearance.MouseOverBackColor = primary ? ControlPaint.Dark(colors.Accent,0.08F) : colors.Incoming;
            button.FlatAppearance.MouseDownBackColor = primary ? ControlPaint.Dark(colors.Accent,0.15F) : colors.Outgoing;
            if (button==avatar) button.BackColor=colors.Canvas;
        } else if (!(control is ColorChoice) && !(control is MessageBubble)) {
            control.ForeColor = control==model || control==messageStatus ? colors.Accent : colors.Ink;
            if (control==chatRule || control is ThemeDivider) control.BackColor = colors.Border;
            else if (control==composer || control==replyBox) control.BackColor=colors.Soft;
            else if (control is TextBoxBase || control is TextFieldSurface || control is ListControl || control==conversation.Parent) control.BackColor=colors.Incoming;
            else control.BackColor=colors.Canvas;
        }
        foreach (Control child in control.Controls) ApplyTheme(child,colors);
    }
    sealed class MenuColors : ProfessionalColorTable {
        readonly PetTheme theme;
        public MenuColors(PetTheme colors) { theme=colors; }
        public override Color ToolStripDropDownBackground { get { return theme.Canvas; } }
        public override Color MenuBorder { get { return theme.Border; } }
        public override Color MenuItemBorder { get { return theme.Border; } }
        public override Color MenuItemSelected { get { return theme.Outgoing; } }
        public override Color ImageMarginGradientBegin { get { return theme.Soft; } }
        public override Color ImageMarginGradientMiddle { get { return theme.Soft; } }
        public override Color ImageMarginGradientEnd { get { return theme.Soft; } }
        public override Color CheckBackground { get { return theme.Outgoing; } }
        public override Color CheckSelectedBackground { get { return theme.Outgoing; } }
    }
    static void ApplyMenuTheme(ContextMenuStrip menu,PetTheme colors) {
        if (menu==null) return;
        menu.Renderer=new ToolStripProfessionalRenderer(new MenuColors(colors));
        menu.BackColor=colors.Canvas; menu.ForeColor=colors.Ink;
        foreach (ToolStripItem item in menu.Items) item.ForeColor=colors.Ink;
    }

    static Point Clamp(Point p, Rectangle bounds, Size size) {
        return new Point(Math.Max(bounds.Left, Math.Min(p.X,bounds.Right-size.Width)),
                         Math.Max(bounds.Top, Math.Min(p.Y,bounds.Bottom-size.Height)));
    }
    void Place(Form f) {
        WithPanelDpi(() => PlaceOnPetMonitor(f),f == notice);
    }
    void PlaceOnPetMonitor(Form f) {
        var area = Screen.FromControl(this).WorkingArea;
        int gap = f == notice ? new ChatGrid(notice.MonitorDpi((int)Math.Round(panelScale*96))).Px(8) : Px(8);
        int alignX = Left + Width/2 < area.Left + area.Width/2 ? Left : Right - f.Width;
        var desired = new Point(alignX,Top - gap - f.Height);
        if (desired.Y < area.Top) {
            if (Bottom + gap + f.Height <= area.Bottom) desired.Y = Bottom + gap;
            else if (Right + gap + f.Width <= area.Right) desired = new Point(Right + gap,Top - f.Height/2 + Height/2);
            else if (Left - gap - f.Width >= area.Left) desired = new Point(Left - gap - f.Width,Top - f.Height/2 + Height/2);
        }
        f.Location = Clamp(desired,area,f.Size);
    }
    void Surface(Form f,string title,int width,int height,PetTheme palette=null) {
        var colors=palette ?? theme;
        f.Text = title; f.AccessibleName = title; f.AutoScaleMode = AutoScaleMode.None;
        f.FormBorderStyle = FormBorderStyle.None; f.StartPosition = FormStartPosition.Manual;
        f.ShowInTaskbar = false; f.TopMost = true; f.BackColor = colors.Canvas; f.ForeColor = colors.Ink;
        f.Font = UiFont(9); f.ClientSize = PanelSize(width,height);
        RoundControl(f);
        f.Paint += (s,e) => {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using (var perimeter=BubbleShape(f.ClientSize.Width,f.ClientSize.Height))
            using (var pen = new Pen((palette ?? theme).Border))
                e.Graphics.DrawPath(pen,perimeter);
        };
    }
    static GraphicsPath BubbleShape(int width,int height) {
        var edge = new GraphicsPath();
        if (width<2 || height<2) return edge;
        int diameter=Math.Min(Px(20),Math.Min(width,height)-1);
        int right=width-1-diameter, bottom=height-1-diameter;
        edge.AddArc(0,0,diameter,diameter,180,90);
        edge.AddArc(right,0,diameter,diameter,270,90);
        edge.AddArc(right,bottom,diameter,diameter,0,90);
        edge.AddArc(0,bottom,diameter,diameter,90,90);
        edge.CloseFigure(); return edge;
    }
    internal static void RoundControl(Control control) {
        EventHandler resize=(s,e)=>{
            if (control.Width<2 || control.Height<2) return;
            using (var shape=BubbleShape(control.Width+1,control.Height+1)) {
                var old=control.Region;
                control.Region=new Region(shape);
                if (old!=null) old.Dispose();
            }
        };
        control.SizeChanged+=resize;
        resize(control,EventArgs.Empty);
    }
    sealed class ThemeDivider : Panel { }
    class RoundedPanel : Panel {
        public RoundedPanel() {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) {
            var g=e.Graphics;
            g.Clear(Parent==null ? BackColor : Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using (var shape=BubbleShape(Width,Height))
            using (var fill=new SolidBrush(BackColor)) g.FillPath(fill,shape);
        }
    }
    sealed class TextFieldSurface : RoundedPanel { }
    void AddTextField(Control owner,TextBox text,int x,int y,int width,int height) {
        var field=new TextFieldSurface {BackColor=theme.Incoming};
        BoundsInUnits(field,x,y,width,height);
        text.BorderStyle=BorderStyle.None;
        text.BackColor=field.BackColor;
        int inset=Px(9);
        text.SetBounds(inset,(field.Height-text.PreferredHeight)/2,field.Width-2*inset,text.PreferredHeight);
        field.Controls.Add(text);
        field.Click+=delegate { text.Focus(); };
        text.GotFocus+=delegate { field.Invalidate(); };
        text.LostFocus+=delegate { field.Invalidate(); };
        field.Paint+=delegate(object sender,PaintEventArgs args) {
            args.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using (var shape=BubbleShape(field.Width,field.Height))
            using (var pen=new Pen(text.Focused ? field.ForeColor : field.BackColor))
                args.Graphics.DrawPath(pen,shape);
        };
        owner.Controls.Add(field);
        RoundControl(field);
    }
    void AddChoiceField(Control owner,Control choice,int x,int y,int width,int height) {
        var field=new TextFieldSurface { BackColor=theme.Incoming };
        BoundsInUnits(field,x,y,width,height);
        int inset=Px(8);
        choice.SetBounds(inset,0,field.Width-2*inset,choice.Height);
        choice.Top=Math.Max(0,(field.Height-choice.Height)/2);
        field.Controls.Add(choice);
        field.Click+=delegate { choice.Focus(); };
        owner.Controls.Add(field);
        RoundControl(field);
        RoundControl(choice);
    }
    sealed class RoundedButton : Button {
        public Action<PaintEventArgs> PaintContent;
        bool hovered, pressed;
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered=true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered=false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed=e.Button==MouseButtons.Left; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed=false; Invalidate(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); pressed=false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            g.Clear(Parent==null ? SystemColors.Window : Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Color background=pressed && hovered ? FlatAppearance.MouseDownBackColor :
                hovered ? FlatAppearance.MouseOverBackColor : BackColor;
            if (!Enabled || background.IsEmpty) background=BackColor;
            using (var shape=BubbleShape(Width,Height))
            using (var fill=new SolidBrush(background)) g.FillPath(fill,shape);
            if (PaintContent!=null) PaintContent(e);
            else TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled ? ForeColor : SystemColors.GrayText,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues && Width>8 && Height>8) {
                var state=g.Save();
                g.TranslateTransform(3,3);
                using (var focus=BubbleShape(Width-6,Height-6))
                using (var pen=new Pen(ForeColor) {DashStyle=DashStyle.Dot}) g.DrawPath(pen,focus);
                g.Restore(state);
            }
        }
    }
    Label Caption(Control owner, string words, int x, int y, int w, int h, float size, bool bold) {
        var label = new Label { Text = words, ForeColor = theme.Ink, Font = UiFont(size,bold ? FontStyle.Bold : FontStyle.Regular), TextAlign = ContentAlignment.MiddleLeft };
        BoundsInUnits(label,x,y,w,h); owner.Controls.Add(label); return label;
    }
    Button ButtonAt(Control owner, string text,int x,int y,int w,int h, Action action,bool primary) {
        var b = new RoundedButton { Text = text, AccessibleName = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            Tag=primary, BackColor = primary ? theme.Accent : theme.Soft, ForeColor = primary ? theme.OnAccent : theme.Ink, UseVisualStyleBackColor = false };
        b.FlatAppearance.BorderSize = 0; BoundsInUnits(b,x,y,w,h); owner.Controls.Add(b);
        b.Click += delegate { action(); }; return b;
    }
    void ShowEditor() {
        if (petHidden) TogglePet();
        notice.Hide(); Place(editor);
        if (!editor.Visible) WithPanelDpi(() => editor.Show());
        editor.Activate(); input.Focus();
    }

    void BuildEditor() {
        Surface(editor,"Blink",410,433);
        petName = Caption(editor,"Blink",16,7,142,36,17,true); petName.AutoEllipsis = true;
        BoundsInUnits(model,164,12,166,27); model.Text = "Checking local AI…"; model.TextAlign = ContentAlignment.MiddleLeft;
        model.ForeColor = theme.Accent; model.AutoEllipsis = true; editor.Controls.Add(model);
        model.Cursor = Cursors.Hand; model.Click += async delegate { await CheckModel(); Say(model.Text); };
        ButtonAt(editor,"Hide",340,12,54,26,() => editor.Hide(),false);
        var chatArea = new RoundedPanel { BackColor = theme.Incoming, Padding = new Padding(Px(10),Px(8),Px(10),Px(8)) };
        BoundsInUnits(chatArea,16,54,378,121); editor.Controls.Add(chatArea); RoundControl(chatArea);
        editorMotion = new ConversationMotion(editor,chatArea);
        conversation.Dock = DockStyle.Fill; conversation.BackColor = theme.Incoming;
        conversation.ForeColor = theme.Ink; conversation.ReadOnly = true; conversation.AccessibleName = "Conversation";
        conversation.BorderStyle = BorderStyle.None; conversation.DetectUrls = false;
        conversation.Font = UiFont(10); chatArea.Controls.Add(conversation);
        Say(profile.Greeting());
        input.Font = UiFont(11); input.MaxLength = 1200;
        input.AccessibleName = "Message"; AddTextField(editor,input,16,183,306,30);
        input.HandleCreated += delegate { SendMessageNative(input.Handle,0x1501,new IntPtr(1),"Message Blink…"); };
        send = ButtonAt(editor,"Send",330,183,64,30,async () => await SendMessage(),true);
        input.KeyDown += async (s,e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SendMessage(); } };
        ButtonAt(editor,"Set manually",16,222,113,29,Manual,false);
        ButtonAt(editor,"Test in 10 seconds",137,222,151,29,TestReminder,false);
        ButtonAt(editor,"Hide pet",299,222,95,29,TogglePet,false);
        taskHeading = Caption(editor,"Active tasks",16,263,238,25,11,true);
        messagesButton = ButtonAt(editor,"Messages",150,261,112,29,() => OpenInbox(),false);
        ButtonAt(editor,"Customize pet",271,261,123,29,Customize,false);
        tasks.AccessibleName = "Active tasks"; tasks.DisplayMember = "Title";
        BoundsInUnits(tasks,16,293,378,83); tasks.BackColor = theme.Incoming; tasks.Font = UiFont(10);
        tasks.IntegralHeight = false; tasks.HorizontalScrollbar = true; editor.Controls.Add(tasks);
        tasks.BorderStyle=BorderStyle.None; RoundControl(tasks);
        var manage = new ContextMenuStrip();
        RoundControl(manage);
        manage.Items.Add("Remove task",null,(s,e) => RemoveSelected());
        tasks.ContextMenuStrip = manage;
        tasks.MouseDown += (s,e) => {
            if (e.Button == MouseButtons.Right) tasks.SelectedIndex = tasks.IndexFromPoint(e.Location);
        };
        tasks.KeyDown += (s,e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };
        tasks.SelectedIndexChanged += delegate {
            if (refreshing) return;
            var t = tasks.SelectedItem as TaskItem;
            focusId = t == null ? null : t.Id;
            if (t != null) Say(Describe(t));
        };
        ButtonAt(editor,"Snooze 10 min",16,388,117,29,() => Quick("snooze",ActiveId()),false);
        ButtonAt(editor,"Draft ready",140,388,91,29,() => Quick("draft",ActiveId()),false);
        ButtonAt(editor,"Finish task",238,388,98,29,() => {
            var t = Get(ActiveId()); if (t == null) { Say("Select a task first."); return; }
            if (t.Submission && !ShowChatDialog(editor,"Confirm submission","Have you submitted “" + t.Title + "”?",theme,"Mark submitted")) return;
            Quick(t.Submission ? "submitted" : "done",t.Id);
        },true);
        editor.KeyPreview = true; editor.KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape) editor.Hide(); };
        editor.FormClosing += (s,e) => { if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; editor.Hide(); } };
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]
    static extern IntPtr SendMessageNative(IntPtr window,int message,IntPtr value,string text);
    async Task CheckModel() {
        try {
            var checking=Language.ModelStatus();
            string state;
            using (checking.IsCompleted ? null : editorMotion.BeginBusy(theme,profile.EyeHeight))
                state=await checking;
            if (editor.IsDisposed) return;
            model.Text = state; hints.SetToolTip(model,state + " · Click to check again.");
        } catch { if (!editor.IsDisposed) model.Text = "Local AI unavailable"; }
    }
    void Line(string who,string message) {
        if (conversation.TextLength > 18000) conversation.Clear();
        if (conversation.TextLength > 0) conversation.AppendText("\n\n");
        conversation.SelectionColor = theme.Accent; conversation.AppendText(who + "   ");
        conversation.SelectionColor = theme.Ink; conversation.AppendText(message);
        conversation.SelectionStart = conversation.TextLength; conversation.ScrollToCaret();
    }
    void Say(string text) { Line(profile.Name,text); }
    TaskItem Get(string id) { return store.FindActive(id); }
    string ActiveId() { return focusId; }
    void RemoveSelected() {
        var t = Get(focusId);
        if (t == null || !ShowChatDialog(editor,"Remove task","Remove “" + t.Title + "” and its reminders?",theme,"Remove task")) return;
        try { store.Delete(t.Id); RefreshTasks(null); SyncInbox(); Say("Removed " + t.Title + "."); }
        catch(Exception e) { SetExpression(EyeExpression.Sad); Say("I couldn’t remove that task. " + e.Message); }
    }
    void RefreshTasks(string id) {
        refreshing = true; tasks.BeginUpdate();
        try {
            tasks.Items.Clear();
            foreach (var t in TaskPriorities.Order(store.Items.Where(t=>t.Stage!="done"),DateTime.UtcNow)) {
                int index = tasks.Items.Add(t);
                if (t.Id == id) tasks.SelectedIndex = index;
            }
            focusId = Get(id) == null ? null : id;
            int count = tasks.Items.Count;
            taskHeading.Text = count == 0 ? "No active tasks" : "Active tasks  ·  " + count;
            foreach (Control control in editor.Controls)
                if (control.Top >= tasks.Top) control.Visible = count > 0;
            editor.ClientSize = PanelSize(410,count == 0 ? 303 : 433);
            if (editor.Visible) Place(editor);
        } finally { tasks.EndUpdate(); refreshing = false; }
    }
    static string Time(DateTime utc) { return utc.ToLocalTime().ToString("ddd d MMM yyyy, h:mm tt"); }
    static string Describe(TaskItem t) {
        var parts = new List<string> { t.Title + (t.Stage == "draft ready" ? " (draft ready)" : "") };
        if (!String.IsNullOrWhiteSpace(t.File) && t.Title.IndexOf(t.File,StringComparison.OrdinalIgnoreCase)<0) parts.Add("File: " + t.File);
        if (t.CheckUtc.HasValue) parts.Add("Check-in " + Time(t.CheckUtc.Value));
        if (t.DeadlineUtc.HasValue) parts.Add("Due " + Time(t.DeadlineUtc.Value));
        if (t.WarnUtc.HasValue) parts.Add("Heads-up " + Time(t.WarnUtc.Value));
        return String.Join(" · ",parts);
    }
    bool Persist(TaskItem t) {
        try { store.Save(t); RefreshTasks(t.Id); SetExpression(EyeExpression.Happy); return true; }
        catch(Exception e) { SetExpression(EyeExpression.Sad); Say("I couldn’t save that change. " + e.Message); ShowEditor(); return false; }
    }
    static TaskItem NewItem(string title) {
        return new TaskItem { Id = Guid.NewGuid().ToString("N"), Title = title, File = "", Stage = "working" };
    }
    static void SetDeadline(TaskItem t,DateTime deadline) {
        t.DeadlineUtc = deadline;
        t.WarnUtc = deadline.AddMinutes(-30) > DateTime.UtcNow ? (DateTime?)deadline.AddMinutes(-30) : null;
    }
    void TestReminder() {
        var t = NewItem("Your 10-second test"); t.Id = "test-" + t.Id; t.CheckUtc = DateTime.UtcNow.AddSeconds(10);
        if (Persist(t)) Say("Test set. Hide this bubble and I’ll message you in 10 seconds.");
    }

    sealed class ColorChoice : RadioButton {
        readonly PetTheme palette;
        public ColorChoice(string name,PetTheme colors) {
            Text=name; AccessibleName=name; palette=colors;
            AutoSize=false; Appearance=Appearance.Button; FlatStyle=FlatStyle.Flat;
            Cursor=Cursors.Hand; Font=UiFont(8);
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.Clear(Parent==null ? BackColor : Parent.BackColor);
            using (var shape=BubbleShape(Width,Height))
            using (var fill=new SolidBrush(Checked ? palette.Outgoing : palette.Soft))
            using (var edge=new Pen(Checked ? palette.Accent : palette.Border,Checked?Px(2):1)) {
                g.FillPath(fill,shape); g.DrawPath(edge,shape);
            }
            int side=Math.Min(Px(31),Height/2);
            PetArtwork.Draw(g,new Rectangle((Width-side)/2,Px(6),side,side),palette.Coat,false,false,false,false,13);
            if (Checked) using (var mark=new Pen(palette.Accent,Math.Max(1,Px(2)))) {
                g.DrawLines(mark,new[]{ new Point(Width-Px(13),Px(9)),new Point(Width-Px(10),Px(12)),new Point(Width-Px(5),Px(6)) });
            }
            var caption=new Rectangle(Px(2),Px(37),Width-Px(4),Height-Px(38));
            TextRenderer.DrawText(g,Text,Font,caption,palette.Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(3,3,Width-6,Height-6));
        }
    }
    void CustomizationInfo(Form dialog,string label,int y,string summary,string explanation,Func<PetTheme> previewColors) {
        var info=ButtonAt(dialog,"ⓘ",315,y,26,22,
            ()=>ShowChatDialog(dialog,label,explanation,previewColors()),false);
        info.AccessibleName="About "+label.ToLowerInvariant();
        info.AccessibleDescription=summary;
        info.Font=UiFont(11);
        hints.SetToolTip(info,summary);
    }
    bool ShowChatDialog(Form owner,string label,string explanation,PetTheme colors,string confirm=null) {
        using (var popup=new ConversationPopover()) {
            const int width=328;
            Surface(popup,label,width,160,colors);
            popup.StartPosition=owner==null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            var portrait=new Panel();
            BoundsInUnits(portrait,14,12,38,38);
            portrait.Paint+=(s,e)=>PetArtwork.Draw(e.Graphics,portrait.ClientRectangle,colors.Coat,
                false,false,false,false,profile.EyeHeight,profile.RestingExpression);
            popup.Controls.Add(portrait);
            Caption(popup,label,61,13,212,34,14,true);
            var close=ButtonAt(popup,"×",284,13,30,30,popup.Close,false);
            close.AccessibleName=confirm==null ? "Close information" : "Close confirmation";
            close.Font=UiFont(15);
            popup.CancelButton=popup.AcceptButton=close;
            var divider=new ThemeDivider();
            BoundsInUnits(divider,1,63,width-2,1);
            popup.Controls.Add(divider);
            var bubble=new MessageBubble {
                Text=explanation, AccessibleName=explanation, UseMnemonic=false, Font=UiFont(10),
                BackColor=colors.Incoming, ForeColor=colors.Ink, Padding=new Padding(Px(12),Px(10),Px(12),Px(10))
            };
            int bubbleWidth=Px(width-28);
            int textHeight=TextRenderer.MeasureText(explanation,bubble.Font,
                new Size(bubbleWidth-bubble.Padding.Horizontal,Int32.MaxValue),MessageBubble.LayoutFlags).Height;
            bubble.SetBounds(Px(14),Px(77),bubbleWidth,textHeight+bubble.Padding.Vertical);
            popup.Controls.Add(bubble);
            int bottom=bubble.Bottom+Px(14);
            if (confirm!=null) {
                int actionY=(int)Math.Round(bottom/panelScale);
                var cancel=ButtonAt(popup,"Cancel",94,actionY,87,31,popup.Close,false);
                popup.CancelButton=cancel;
                popup.AcceptButton=ButtonAt(popup,confirm,190,actionY,124,31,
                    ()=>popup.DialogResult=DialogResult.OK,true);
                bottom=Px(actionY+45);
            }
            popup.ClientSize=new Size(Px(width),bottom);
            ApplyTheme(popup,colors);
            return (owner==null ? popup.ShowDialog() : popup.ShowDialog(owner))==DialogResult.OK;
        }
    }
    void AddSettingsHeader(Form dialog,string title,int width) {
        foreach (Control control in dialog.Controls) control.Top+=Px(50);
        Caption(dialog,title,16,9,width-68,30,14,true);
        var close=ButtonAt(dialog,"×",width-46,9,30,30,dialog.Close,false);
        close.AccessibleName="Close "+title.ToLowerInvariant();
        close.Font=UiFont(15);
        if (dialog.CancelButton==null) dialog.CancelButton=close;
        var divider=new ThemeDivider();
        BoundsInUnits(divider,1,47,width-2,1);
        dialog.Controls.Add(divider);
    }
    MessageBubble PreviewBubble(Control parent,string text,int x,int y,int width,int height) {
        var bubble=new MessageBubble {Text=text,UseMnemonic=false,Font=UiFont(9),
            Padding=new Padding(Px(9),Px(6),Px(9),Px(3))};
        BoundsInUnits(bubble,x,y,width,height);
        parent.Controls.Add(bubble);
        return bubble;
    }
    void Customize() {
        using (var dialog = new ConversationPopover()) {
            Surface(dialog,"Customize pet",357,618);
            Form owner=notice.Visible ? notice : editor.Visible ? editor : Visible ? this : null;
            dialog.StartPosition = owner==null || owner==this ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            var desiredSize=dialog.ClientSize;
            var previewTheme=theme;
            int availableHeight=Math.Max(260,Screen.FromControl(owner ?? this).WorkingArea.Height-72);
            dialog.AutoScroll=true;
            dialog.ClientSize=new Size(desiredSize.Width+(desiredSize.Height>availableHeight ? SystemInformation.VerticalScrollBarWidth : 0),
                Math.Min(desiredSize.Height,availableHeight));
            Caption(dialog,"Pet name",16,9,320,20,10,true);
            var name = new TextBox { AccessibleName = "Pet name", Text = profile.Name, MaxLength = 32 };
            AddTextField(dialog,name,16,32,325,26);
            Caption(dialog,"Characteristic",16,66,288,20,10,true);
            CustomizationInfo(dialog,"Characteristic",65,"Changes details in Blink’s eyes and movement.",
                "A characteristic changes details in Blink’s eyes and movement. For example, Sleepy gives Blink droopy eyes and slower blinks.",()=>previewTheme);
            var trait = new ComboBox { AccessibleName = "Characteristic", MaxLength = 160 };
            trait.Items.AddRange(new string[] { "Curious","Sleepy","Energetic","Gentle" });
            trait.Text = profile.Character; trait.FlatStyle=FlatStyle.Flat;
            AddChoiceField(dialog,trait,16,90,325,29);
            Caption(dialog,"Personality",16,127,288,20,10,true);
            CustomizationInfo(dialog,"Personality",126,"Sets how Blink talks and reacts.",
                "Personality sets how Blink talks and reacts. A Playful Blink can wink and use emoji, even when you pair it with the Sleepy characteristic.",()=>previewTheme);
            var tone = Choose(dialog,"Personality",150,PetProfile.Personalities,profile.Personality);
            Caption(dialog,"Emoji and kaomoji",16,187,320,20,10,true);
            var emoji = Choose(dialog,"Emoji and kaomoji",210,PetProfile.EmojiChoices,profile.EmojiChoice);
            Caption(dialog,"Pet and chat color",16,247,320,20,10,true);
            const int paletteWidth=325, swatchGap=5;
            var choices = new Panel { AccessibleName="Appearance" }; BoundsInUnits(choices,16,271,paletteWidth,68); dialog.Controls.Add(choices);
            var preview = new Panel { AccessibleName="Personality and color preview" }; BoundsInUnits(preview,16,349,325,72); dialog.Controls.Add(preview);
            var portrait = new Panel { AccessibleName="Preview pet expression" };
            BoundsInUnits(portrait,4,25,42,42); preview.Controls.Add(portrait);
            var samplePet=PreviewBubble(preview,"",53,35,243,30);
            var sampleUser=PreviewBubble(preview,"Remind me to read at 4:30 PM",124,3,196,26);
            samplePet.AccessibleName="Preview Blink’s reply";
            var previewMotion=new ConversationMotion(dialog,preview);
            var sampleProfile=profile.Copy();
            portrait.Paint+=(s,e)=>PetArtwork.Draw(e.Graphics,portrait.ClientRectangle,previewTheme.Coat,false,
                false,false,false,sampleProfile.EyeHeight,sampleProfile.RestingExpression);
            Action showPersonality=()=>{
                sampleProfile.Personality=(string)tone.SelectedItem;
                sampleProfile.Character=trait.Text.Trim();
                sampleProfile.EmojiChoice=(string)emoji.SelectedItem;
                samplePet.Text=sampleProfile.StyleResponse("Saved. Read at 4:30 PM.","create");
                portrait.Invalidate();
            };
            Action<PetTheme> showPreview = colors => {
                ApplyTheme(dialog,colors);
                preview.BackColor=colors.Canvas; samplePet.BackColor=colors.Incoming; sampleUser.BackColor=colors.Outgoing;
                portrait.BackColor=colors.Canvas;
                samplePet.ForeColor=sampleUser.ForeColor=colors.Ink; choices.Invalidate(true);
                if (dialog.Visible && previewTheme!=colors) previewMotion.Transition(previewTheme,colors,profile.EyeHeight);
                previewTheme=colors;
                showPersonality();
            };
            tone.SelectedIndexChanged+=delegate { showPersonality(); };
            emoji.SelectedIndexChanged+=delegate { showPersonality(); };
            trait.TextChanged+=delegate { showPersonality(); };
            string selectedColor=profile.Appearance;
            for (int i=0;i<PetProfile.Appearances.Length;i++) {
                string colorName=PetProfile.Appearances[i];
                var colors=PetTheme.For(colorName);
                var option=new ColorChoice(colorName,colors);
                int left=i*(paletteWidth+swatchGap)/PetProfile.Appearances.Length;
                int right=(i+1)*(paletteWidth+swatchGap)/PetProfile.Appearances.Length-swatchGap;
                BoundsInUnits(option,left,0,right-left,68); choices.Controls.Add(option);
                option.Checked=colorName==selectedColor;
                option.CheckedChanged+=delegate { if (option.Checked) { selectedColor=colorName; showPreview(colors); } };
            }
            Caption(dialog,"Pet size",16,430,320,20,10,true);
            var petSize = Choose(dialog,"Pet size",453,PetProfile.Sizes,profile.SizeChoice);
            var error = Caption(dialog,"",16,484,325,32,9,false);
            var cancel = ButtonAt(dialog,"Cancel",145,522,90,32,() => dialog.Close(),false);
            dialog.CancelButton = cancel;
            var originalTheme=theme;
            bool saved=false;
            dialog.AcceptButton = ButtonAt(dialog,"Save",244,522,97,32,() => {
                if (String.IsNullOrWhiteSpace(name.Text)) { error.Text = "Give your pet a name."; name.Focus(); return; }
                var updated = profile.Copy();
                updated.Name = name.Text.Trim(); updated.Character = trait.Text.Trim();
                updated.Personality = (string)tone.SelectedItem; updated.EmojiChoice = (string)emoji.SelectedItem;
                updated.Appearance = selectedColor;
                updated.SizeChoice = (string)petSize.SelectedItem;
                try {
                    updated.Save(dataDirectory); profile = updated; ApplyProfile();
                    saved=true; dialog.Close();
                } catch(Exception e) { SetExpression(EyeExpression.Sad); error.Text = e.Message; }
            },true);
            AddSettingsHeader(dialog,"Customize pet",357);
            showPreview(theme);
            WithPanelDpi(() => { if (owner==null) dialog.ShowDialog(); else dialog.ShowDialog(owner); });
            if (owner==notice && notice.Visible && replyBox.Enabled && replyBox.TextLength>0) replyBox.Focus();
            if (owner==editor && editor.Visible && input.Enabled && input.TextLength>0) input.Focus();
            if (saved && originalTheme!=theme) {
                if (owner==this && Visible && !petHidden && !notice.Visible && !editor.Visible) OpenInbox();
                if (notice.Visible) chatMotion.Transition(originalTheme,theme,profile.EyeHeight);
                else if (editor.Visible) editorMotion.Transition(originalTheme,theme,profile.EyeHeight);
            }
        }
    }
    ComboBox Choose(Form owner,string label,int y,string[] values,string selected,int width=325) {
        var box = new ComboBox { AccessibleName = label, DropDownStyle = ComboBoxStyle.DropDownList };
        box.Items.AddRange(values); box.SelectedItem = selected;
        box.FlatStyle=FlatStyle.Flat;
        AddChoiceField(owner,box,16,y,width,29);
        return box;
    }
    void EditHistoryPeriod() {
        using (var dialog=new ConversationPopover()) {
            Surface(dialog,"Conversation history",347,275);
            dialog.StartPosition=FormStartPosition.CenterParent;
            Caption(dialog,"History period",16,12,162,20,10,true);
            Caption(dialog,"Start day",190,12,139,20,10,true);
            var period=Choose(dialog,"History period",36,PetProfile.HistoryPeriods,profile.HistoryPeriod,151);
            var day=new ComboBox { AccessibleName="Starting day of month", DropDownStyle=ComboBoxStyle.DropDownList };
            for (int i=1;i<=31;i++) day.Items.Add(i);
            day.SelectedItem=profile.HistoryStartDay; day.FlatStyle=FlatStyle.Flat;
            AddChoiceField(dialog,day,190,36,139,29);

            Caption(dialog,"Current period",16,81,314,20,10,true);
            var dates=Caption(dialog,"",16,103,314,24,11,false);
            var hint=Caption(dialog,"",16,131,314,42,9,false);
            var draft=profile.Copy();
            Action preview=delegate {
                draft.HistoryPeriod=(string)period.SelectedItem;
                draft.HistoryStartDay=(int)day.SelectedItem;
                var window=draft.HistoryAt(DateTime.Today);
                dates.Text=window.Start.ToString("d MMM yyyy")+" to "+window.End.AddDays(-1).ToString("d MMM yyyy");
                hint.Text=draft.HistoryPeriod=="6 months" ? "Each period starts in January or July." :
                    draft.HistoryPeriod=="Yearly" ? "Each year starts in January." :
                    draft.HistoryStartDay>28 ? "Shorter months use their last day." : "";
            };
            period.SelectedIndexChanged+=delegate { preview(); };
            day.SelectedIndexChanged+=delegate { preview(); };
            preview();
            var cancel=ButtonAt(dialog,"Cancel",136,177,87,32,() => dialog.Close(),false);
            dialog.CancelButton=cancel;
            dialog.AcceptButton=ButtonAt(dialog,"Save",234,177,95,32,() => {
                var updated=profile.Copy();
                updated.HistoryPeriod=draft.HistoryPeriod; updated.HistoryStartDay=draft.HistoryStartDay;
                try { updated.Save(dataDirectory); }
                catch (Exception e) { hint.Text="Couldn’t save your history settings. "+e.Message; return; }
                profile=updated;
                dialog.DialogResult=DialogResult.OK;
            },true);
            AddSettingsHeader(dialog,"Conversation history",347);
            ApplyTheme(dialog,theme);
            WithPanelDpi(() => dialog.ShowDialog(notice));
            if (dialog.DialogResult==DialogResult.OK && !notice.IsDisposed) ResetHistoryView();
        }
    }
    void Manual() {
        using(var dialog = new ConversationPopover()) {
            Surface(dialog,"Set a reminder",365,315);
            dialog.StartPosition = FormStartPosition.CenterParent;
            Caption(dialog,"Task",14,9,318,22,10,true);
            var name = new TextBox { Text = input.Text.Trim(), AccessibleName = "Task", MaxLength = 500 };
            AddTextField(dialog,name,14,37,337,25);
            var check = DateField(dialog,"Check-in",77,DateTime.Now.AddMinutes(10),true);
            var due = DateField(dialog,"Deadline",114,DateTime.Now.AddDays(1),false);
            var upload = new CheckBox { Text = "This requires a submission" }; BoundsInUnits(upload,14,154,330,26); dialog.Controls.Add(upload);
            var error = Caption(dialog,"",14,181,335,34,9,false);
            ButtonAt(dialog,"Save reminder",194,220,156,31,() => {
                var t = NewItem(name.Text.Trim());
                if (t.Title.Length == 0 || (!check.Checked && !due.Checked)) { error.Text = "Give the task a name and select at least one time."; return; }
                if ((check.Checked && check.Value <= DateTime.Now) || (due.Checked && due.Value <= DateTime.Now)) { error.Text = "Choose a future time for each selected event."; return; }
                t.Submission = upload.Checked;
                if (check.Checked) t.CheckUtc = check.Value.ToUniversalTime();
                if (due.Checked) SetDeadline(t,due.Value.ToUniversalTime());
                if (Persist(t)) { input.Clear(); Say("Saved. " + Describe(t)); dialog.Close(); }
            },true);
            AddSettingsHeader(dialog,"Set a reminder",365);
            ApplyTheme(dialog,theme);
            WithPanelDpi(() => dialog.ShowDialog(editor));
        }
    }
    DateTimePicker DateField(Form parent,string name,int y,DateTime time,bool enabled) {
        Caption(parent,name,14,y,78,26,9,false);
        var picker = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd dd MMM yyyy   HH:mm:ss", Value = time, ShowCheckBox = true, Checked = enabled, AccessibleName = name };
        AddChoiceField(parent,picker,96,y,255,29);
        return picker;
    }
    bool TryOpenChecklist(out string error) {
        try {
            store.RefreshChecklist();
            using (var viewer = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(store.ChecklistPath) { UseShellExecute=true })) { }
            error=null; return true;
        } catch(Exception e) {
            error="I couldn’t open the checklist at "+store.ChecklistPath+". "+e.Message;
            return false;
        }
    }
    static bool ChecklistOpenRequest(string words) {
        return Regex.IsMatch(words,@"^\s*(?:(?:can|could|would) you\s+)?(?:please\s+)?open\s+(?:(?:my|the|blink)\s+)?check\s*list(?:\s+file)?[.!?]?\s*$",RegexOptions.IgnoreCase);
    }
    ChatPrompt ReadQuestion(string messageId) {
        var saved = store.Question(messageId);
        if (saved != null) return saved;
        // Older builds saved the visible exchange without its canonical question.
        var tail = historySnapshot.AsEnumerable().Reverse().Where(e=>e.MessageId==messageId).Take(2).ToArray();
        if (tail.Length == 2 && tail[0].FromPet && !tail[1].FromPet &&
            Regex.IsMatch(tail[0].Text,@"^(?:Which date do you mean|That time has passed|What future date|What time on |Do you mean |Which task do you mean\?|Did you submit )",RegexOptions.IgnoreCase))
            return new ChatPrompt { Context="User: "+tail[1].Text+"\nBlink: "+tail[0].Text };
        return null;
    }
    async Task<bool> SendMessage(string typed = null,ConversationChoice chat = null) {
        string words = (typed ?? input.Text).Trim();
        if (busy || words.Length == 0) return false;
        var target = chat ?? new ConversationChoice { MessageId=GlobalChat,TaskId=GlobalChat };
        string messageId = target.MessageId;
        bool newRequest = Language.IsNewRequest(words);
        var saved = newRequest ? null : ReadQuestion(messageId);
        string thread = saved == null ? "" : saved.Context;
        string selection = saved != null && saved.SelectedTaskId != null ? saved.SelectedTaskId :
            target.TaskId == GlobalChat ? focusId : target.TaskId;
        var current = Get(selection);
        busy = true; send.Enabled = false; RefreshPet();
        try {
            var updated=profile.Copy();
            string preferenceReply;
            if (updated.TryChatPreference(words,out preferenceReply)) {
                updated.Save(dataDirectory);
                profile=updated;
                ApplyProfile();
                try {
                    store.CommitChat(messageId,target.TaskId,words,preferenceReply,null,ReadQuestion(messageId));
                } catch (IOException) {
                    Say(preferenceReply+" The latest reply could not be added to chat history.");
                    if (chat!=null) messageStatus.Text="Preferences saved. Chat history is unavailable.";
                    return true;
                }
                SetExpression(EyeExpression.Happy);
                Line("You",words); Say(preferenceReply); SyncAfterChat(messageId);
                if (chat==null) input.Clear();
                return true;
            }
            if (ChecklistOpenRequest(words)) {
                string error;
                string result=TryOpenChecklist(out error)?"Opened your checklist at "+store.ChecklistPath+".":error;
                store.Chat(messageId,target.TaskId,words,result); Line("You",words); Say(result); SyncAfterChat(messageId);
                if (chat==null) input.Clear(); return true;
            }
            var tasks=store.Items;
            Intent command = Language.ReminderListQuery(words,DateTime.Now,tasks);
            if (command == null) command=TaskCommands.ParseMemory(words,tasks,current);
            if (command == null && target.Pending)
                command=Language.ReminderProgressReply(words,Get(target.TaskId),tasks);
            if (command == null && target.Pending && saved == null && !newRequest &&
                Regex.IsMatch(words,@"^(?:yes|yep|yeah|no|nope|thanks(?: so much| a lot)?|thank you(?: so much| very much)?|got it|ok(?:ay)?|sure|noted)[.!?]*$",RegexOptions.IgnoreCase)) {
                var pet = historySnapshot.LastOrDefault(e=>e.MessageId==messageId && e.FromPet);
                bool submitted = current != null && current.Submission && pet != null &&
                    Regex.IsMatch(words,@"^(?:yes|yep|yeah)[.!]?$",RegexOptions.IgnoreCase) &&
                    Regex.IsMatch(pet.Text,@"(?:have you submitted|did you (?:manage to )?submit|did (?:the|your) upload go through)",RegexOptions.IgnoreCase);
                command = new Intent {Action=submitted?"submitted":"ack",Id=target.TaskId};
            }
            if (command == null) {
                string request = words;
                if (saved!=null && Regex.IsMatch(thread,@"^User: (?:snooze|check (?:in )?again|remind me again)",RegexOptions.IgnoreCase) &&
                    Language.IsRelativeReply(words))
                    request = "Snooze " + words;
                var reading = Language.Read(request,DateTime.Now,tasks,
                    current,thread,profile,reminderReply:target.Pending && !newRequest);
                if (reading.IsCompleted) command = await reading;
                else using (chatMotion.BeginBusy(theme,profile.EyeHeight))
                    using (editorMotion.BeginBusy(theme,profile.EyeHeight)) command = await reading;
            }
            if (editor.IsDisposed || notice.IsDisposed) return false;
            if (command == null) command = new Intent { Action="ask",Reply="What task and time should I use?" };
            bool applied = CommitCommand(target,words,command,selection,thread);
            if (applied && chat == null) input.Clear();
            return applied;
        } catch (Exception) {
            if (!editor.IsDisposed) {
                SetExpression(EyeExpression.Sad);
                messageStatus.Text="I couldn’t save that change. Your message is still here.";
                if (chat==null) Say(messageStatus.Text);
            }
            return false;
        } finally { if (!editor.IsDisposed) { busy=false; send.Enabled=true; RefreshPet(); } }
    }
    bool CommitCommand(ConversationChoice conversation,string words,Intent command,string selection,string previous) {
        string id = conversation.MessageId;
        string reply = command.Reply;
        var task = command.Action=="create" ? NewItem(command.Title) : Get(command.Id ?? selection);
        bool answer = conversation.Pending && task!=null && task.Id==conversation.TaskId;
        TaskItem change = null;
        ChatPrompt question = null;
        if (command.Action=="triage") {
            var now=DateTime.UtcNow;
            task = TaskPriorities.Order(store.Items.Where(t=>t.Stage!="done"),now).FirstOrDefault();
            reply = TaskPriorities.FocusReply(task,now);
            answer=false;
        } else if (command.Action=="list") {
            answer=false;
        } else if (command.Action!="ask") {
            if (task==null) { command.Action="ask"; reply="Which active task do you mean?"; }
            else if (command.Action=="done" && task.Submission) {
                command.Action="ask"; reply="Did you submit "+task.Title+"? Reply “I submitted it” once the upload is complete.";
            } else if ((!command.ImmediateCheck && command.CheckUtc<=DateTime.UtcNow) ||
                       (!command.ImmediateDeadline && command.DeadlineUtc<=DateTime.UtcNow)) {
                command.Action="ask"; reply="That time has passed. What future date and time should I use?";
            } else {
                switch(command.Action) {
                    case "prioritize":
                        task.Urgent=command.Urgent;
                        change=task;
                        reply="Updated “"+task.Title+"”. "+TaskPriorities.Describe(task,DateTime.UtcNow);
                        break;
                    case "record-note":
                        task.Notes.Add(new TaskNote {Text=command.NoteText,AtUtc=DateTime.UtcNow});
                        change=task;
                        reply="I saved that note on “"+task.Title+"”.";
                        break;
                    case "working":
                    case "ack":
                        reply=command.Action=="working" ? "You’re still working on "+task.Title+"." : (reply ?? "Got it.");
                        if (answer && command.Action=="ack" && command.Reply==null && task.Id.StartsWith("test-")) { task.Stage="done"; change=task; }
                        break;
                    case "draft":
                        task.Stage="draft ready"; task.CheckUtc=null; change=task;
                        reply=task.Submission?"Draft ready. I’ll keep the upload deadline on your list.":"I’ve marked the draft ready."; break;
                    case "submitted":
                    case "done":
                        task.Stage="done"; task.CheckUtc=null; task.WarnUtc=null; change=task;
                        reply=(task.Submission?"Marked submitted: ":"Completed: ")+task.Title+"."; break;
                    case "cancel":
                        task.Stage="done"; task.Canceled=true; task.CheckUtc=null; task.WarnUtc=null; task.DeadlineUtc=null; change=task;
                        reply="Canceled “"+task.Title+"” and its pending reminders."; break;
                    case "rename":
                        if (String.IsNullOrWhiteSpace(command.Title)) { command.Action="ask"; reply="What new title should I use?"; break; }
                        task.Title=command.Title.Trim(); change=task; reply="Renamed the task to “"+task.Title+"”."; break;
                    case "create":
                    case "edit":
                    case "snooze":
                        if (command.Action=="snooze" && !command.CheckUtc.HasValue) { command.Action="ask"; reply="When should I check in again?"; break; }
                        var savedAt=DateTime.UtcNow;
                        if (command.Action=="create") task.Urgent=command.Urgent;
                        if (command.DeadlineUtc.HasValue && command.Action!="snooze")
                            SetDeadline(task,command.ImmediateDeadline?savedAt:command.DeadlineUtc.Value);
                        if (command.CheckUtc.HasValue) task.CheckUtc=command.ImmediateCheck?savedAt:command.CheckUtc;
                        if (command.Action!="snooze") {
                            if (!String.IsNullOrWhiteSpace(command.Title)) task.Title=command.Title;
                            if (!String.IsNullOrWhiteSpace(command.File)) task.File=command.File;
                            task.Submission |= command.Submission;
                        }
                        if (String.IsNullOrWhiteSpace(task.Title)) { command.Action="ask"; reply="What should I call the task?"; break; }
                        change=task;
                        reply=command.Action=="snooze" ? "I’ll message you again at "+Time(task.CheckUtc.Value)+"." :
                            !task.CheckUtc.HasValue && !task.DeadlineUtc.HasValue ? "Added “"+task.Title+"” to your task list." : "Saved. "+Describe(task);
                        if (command.Action!="snooze" && TaskPriorities.For(task,savedAt)<=TaskPriority.Urgent)
                            reply+="\n"+TaskPriorities.Describe(task,savedAt);
                        break;
                    default:
                        command.Action="ask"; reply="Which task should I add or change?"; break;
                }
            }
        }
        if (command.Action=="ask") {
            answer=false;
            if (String.IsNullOrWhiteSpace(reply)) reply="What should I use for this reminder?";
            question = new ChatPrompt {
                Context=(String.IsNullOrWhiteSpace(previous)?"":previous+"\n")+"User: "+words+"\nBlink: "+(command.ContextReply ?? reply),
                SelectedTaskId=command.Id ?? selection
            };
        }
        reply=profile.StyleResponse(reply,command.Action);
        if (answer) {
            bool keepPending=command.Action=="working" || command.Action=="ack" || command.Action=="record-note" || command.Action=="prioritize";
            if (!store.Answer(id,words,change,reply,keepPending)) { SyncInbox(); return false; }
        } else store.CommitChat(id,conversation.TaskId,words,reply,change,question);
        if (question!=null) SetExpression(EyeExpression.Confused);
        else if (command.Action=="done" || command.Action=="submitted" || command.Action=="create") SetExpression(EyeExpression.Happy);
        Line("You",words); Say(reply);
        if (change!=null || selection!=focusId) RefreshTasks(change==null ? selection : change.Id);
        SyncAfterChat(id); return true;
    }
    void Quick(string action,string id,Action<string> respond = null) {
        respond = respond ?? Say;
        var t = Get(id);
        if (t == null) { ShowEditor(); Say("Select an active task first."); return; }
        string reply;
        switch(action) {
            case "snooze":
                t.CheckUtc = DateTime.UtcNow.AddMinutes(10);
                reply = "I’ll check in on " + t.Title + " at " + Time(t.CheckUtc.Value) + ".";
                break;
            case "done":
            case "draft":
            case "submitted":
                if ((t.Submission && action != "submitted") || action == "draft") {
                    t.Stage = "draft ready"; t.CheckUtc = null;
                    reply = "Draft ready. " + (t.Submission ? "I’ll keep the submission open until you confirm the upload." : "I’ve cleared the writing check-in.");
                } else {
                    t.Stage = "done"; t.CheckUtc = null; t.WarnUtc = null;
                    reply = (t.Submission ? "Marked submitted: " : "Completed: ") + t.Title + ".";
                }
                break;
            default: return;
        }
        if (Persist(t)) { SyncInbox(); respond(profile.StyleResponse(reply,action)); }
    }
    sealed class ConversationChoice {
        public string MessageId, TaskId;
        public bool Pending;

    }
    ConversationChoice SelectedConversation;

    void BuildNotice() {
        Surface(notice,"Blink messages",388,418);
        notice.BackColor = theme.Canvas;
        BoundsInUnits(avatar,14,12,38,38); avatar.BackColor = notice.BackColor; notice.Controls.Add(avatar);
        avatar.FlatStyle=FlatStyle.Flat; avatar.FlatAppearance.BorderSize=0; avatar.UseVisualStyleBackColor=false;
        avatar.AccessibleName="Customize pet"; avatar.Cursor=Cursors.Hand;
        hints.SetToolTip(avatar,"Customize pet"); avatar.Click+=(s,e)=>Customize();
        avatar.PaintContent = e => {
            int size=Math.Min(avatar.Width,avatar.Height);
            if (size<=0) return;
            PetArtwork.DrawAnimated(e.Graphics,size,profile.GetColor(),urgent,false,false,busy,profile.EyeHeight,
                petClock.Elapsed.TotalSeconds,petBlinkPhase,CurrentExpression(),animatePet ? profile.AnimationLevel : 0);
        };
        noticeName = Caption(notice,profile.Name,61,8,255,28,14,true);
        noticeName.AutoEllipsis = true;
        closeChat = ButtonAt(notice,"×",344,13,30,30,() => notice.Hide(),false);
        closeChat.AccessibleName = "Close conversation"; closeChat.Font = UiFont(15);
        closeChat.BackColor = theme.Soft;
        hints.SetToolTip(closeChat,"Close conversation (Esc)");
        BoundsInUnits(messageStatus,62,35,267,19); messageStatus.ForeColor = theme.Accent;
        messageStatus.Font = UiFont(8.5F);
        messageStatus.AutoEllipsis = true; notice.Controls.Add(messageStatus);
        chatRule.BackColor = theme.Border;
        BoundsInUnits(chatRule,1,63,386,1); notice.Controls.Add(chatRule);
        moreOptions=ButtonAt(notice,"More",282,13,56,30,()=>{ optionsOpen=!optionsOpen; RenderNotice(); },false);
        moreOptions.AccessibleName="Conversation options";
        upcoming = ButtonAt(notice,"Upcoming",181,74,81,26,ShowUpcoming,false);
        newReminder = ButtonAt(notice,"New reminder",269,74,104,26,ShowEditor,false);
        notice.Controls.Add(conversationCaption);
        previousPeriod=ButtonAt(notice,"‹",14,105,26,24,()=>MoveHistoryPeriod(-1),false);
        historyRange=ButtonAt(notice,"",44,105,194,24,EditHistoryPeriod,false);
        nextPeriod=ButtonAt(notice,"›",242,105,26,24,()=>MoveHistoryPeriod(1),false);
        olderMessages=ButtonAt(notice,"Older",276,105,46,24,()=>MoveHistoryPage(1),false);
        newerMessages=ButtonAt(notice,"Newer",326,105,46,24,()=>MoveHistoryPage(-1),false);
        previousPeriod.AccessibleName="Previous period"; nextPeriod.AccessibleName="Next period";
        historyRange.AccessibleName="History settings";
        olderMessages.AccessibleName="Older messages"; newerMessages.AccessibleName="Newer messages";
        foreach (var nav in new[]{previousPeriod,nextPeriod,olderMessages,newerMessages}) hints.SetToolTip(nav,nav.AccessibleName);
        hints.SetToolTip(historyRange,"Change conversation history period");
        BoundsInUnits(messageThread,10,110,368,220); messageThread.AutoScroll = true;
        messageThread.AccessibleName = "Message thread";
        messageThread.BackColor = notice.BackColor; notice.Controls.Add(messageThread);
        emptyHistory.AccessibleName="Conversation history status"; emptyHistory.TextAlign=ContentAlignment.MiddleCenter;
        emptyHistory.Visible=false; notice.Controls.Add(emptyHistory); emptyHistory.BringToFront();
        chatMotion = new ConversationMotion(notice,messageThread);

        acknowledge = ButtonAt(notice,"Still working",16,336,106,29,() => AnswerQuick("working","Still working"),false);
        snoozeReply = ButtonAt(notice,"Snooze 10 min",129,336,118,29,() => AnswerQuick("snooze","Snooze 10 min"),false);
        finish = ButtonAt(notice,"Done",254,336,140,29,() => {
            var current = SelectedConversation;
            var t = current == null ? null : Get(current.TaskId);
            if (t != null) AnswerQuick(t.Submission ? "submitted" : "done",t.Submission ? "I submitted it" : "Done");
        },false);
        BoundsInUnits(composer,12,362,364,44);
        composer.BackColor = theme.Soft; notice.Controls.Add(composer); RoundControl(composer);
        replyBox.Font = UiFont(10.5F); replyBox.BorderStyle = BorderStyle.None;
        replyBox.BackColor = composer.BackColor; replyBox.ForeColor = theme.Ink;
        BoundsInUnits(replyBox,12,12,285,24);
        replyBox.MaxLength = 1200; replyBox.AccessibleName = "Reply"; composer.Controls.Add(replyBox);
        replyBox.HandleCreated += delegate { SendMessageNative(replyBox.Handle,0x1501,new IntPtr(1),"Write a reply…"); };
        sendReply = ButtonAt(composer,"↑",325,6,32,32,async () => await SendThreadReply(),true);
        sendReply.AccessibleName = "Send reply"; sendReply.Font = UiFont(13,FontStyle.Bold); hints.SetToolTip(sendReply,"Send reply (Enter)");
        replyBox.KeyDown += async (s,e) => {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SendThreadReply(); }
        };
        notice.KeyPreview = true;
        notice.KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape) notice.Hide(); };
        notice.FormClosing += (s,e) => {
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; notice.Hide(); }
        };
    }
    struct ChatGrid {
        public readonly int Dpi;
        public ChatGrid(int dpi) { Dpi = dpi; }
        public int Px(int units) { return (int)Math.Round(units*Dpi/96.0); }
        public int Units(int pixels) { return (int)Math.Round(pixels*96.0/Dpi); }
        public void Place(Control target,int x,int y,int width,int height) {
            target.SetBounds(Px(x),Px(y),Px(x+width)-Px(x),Px(y+height)-Px(y));
        }
    }
    int lastChatDpi;
    Button moreOptions;
    bool optionsOpen, lastOptionsOpen, lastActions, lastHasPages;
    bool SizeConversation(int messages,bool actions,ChatGrid grid,bool hasPages) {
        bool dpiChanged=lastChatDpi!=grid.Dpi;
        if (dpiChanged) {
            lastChatDpi = grid.Dpi;
            notice.Font = UiFont(9,FontStyle.Regular,grid.Dpi);
            noticeName.Font = UiFont(14,FontStyle.Bold,grid.Dpi);
            messageStatus.Font = UiFont(8.5f,FontStyle.Regular,grid.Dpi);
            closeChat.Font = UiFont(12,FontStyle.Regular,grid.Dpi);
            replyBox.Font = UiFont(10.5f,FontStyle.Regular,grid.Dpi);
            sendReply.Font = UiFont(13,FontStyle.Bold,grid.Dpi);
            foreach (var nav in new[]{historyRange,olderMessages,newerMessages}) nav.Font=UiFont(8.5f,FontStyle.Regular,grid.Dpi);
        }
        var area = Screen.FromControl(this).WorkingArea;
        int width = Math.Min(388,Math.Max(318,grid.Units(area.Width)-12));
        int height = Math.Min(Math.Max(260,grid.Units(area.Height)-12),messages==0 ? 298 : messages==1 ? 351 : 448);
        if (actions && messages<=1) height = Math.Min(grid.Units(area.Height)-12,height+37);
        var targetSize = new Size(grid.Px(width),grid.Px(height));
        bool resized = notice.ClientSize != targetSize;
        if (!resized && !dpiChanged && actions==lastActions && hasPages==lastHasPages && optionsOpen==lastOptionsOpen) return false;
        lastOptionsOpen=optionsOpen;
        lastActions=actions; lastHasPages=hasPages;
        if (resized) notice.ClientSize = targetSize;
        grid.Place(avatar,14,12,38,38);
        grid.Place(moreOptions,width-106,13,56,30);
        grid.Place(noticeName,61,8,width-172,28);
        grid.Place(messageStatus,62,35,width-172,19);
        grid.Place(closeChat,width-44,13,30,30);
        grid.Place(chatRule,1,63,width-2,1);
        grid.Place(newReminder,width-119,74,104,26);
        grid.Place(upcoming,width-207,74,81,26);
        grid.Place(conversationCaption,14,75,width-230,26);
        int navEnd=hasPages ? width-116 : width-14;
        grid.Place(previousPeriod,14,106,26,24); grid.Place(historyRange,44,106,navEnd-74,24);
        grid.Place(nextPeriod,navEnd-26,106,26,24);
        grid.Place(olderMessages,width-111,106,46,24); grid.Place(newerMessages,width-61,106,47,24);
        grid.Place(composer,12,height-56,width-24,44);
        grid.Place(replyBox,12,12,width-88,24);
        grid.Place(sendReply,width-62,6,32,32);
        int y = height-93;
        grid.Place(acknowledge,13,y,90,26); grid.Place(snoozeReply,109,y,104,26);
        grid.Place(finish,219,y,Math.Min(width-232,125),26);
        int top=optionsOpen ? 140 : 70;
        grid.Place(messageThread,10,top,width-20,(actions ? y : height-56)-top-7);
        grid.Place(emptyHistory,20,top+3,width-40,(actions ? y : height-56)-top-13);
        if (resized && notice.Visible) Place(notice);
        return true;
    }
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hwnd,IntPtr rect,IntPtr region,uint flags);
    void RepaintConversation() {
        if (notice.IsHandleCreated && notice.Visible && !notice.IsDisposed && !notice.Disposing)
            RedrawWindow(notice.Handle,IntPtr.Zero,IntPtr.Zero,0x0001|0x0004|0x0080|0x0100|0x0400);
    }
    int badgeCount=-1;
    void UpdateBadge(bool force=false) {
        int unread=outstanding.Count(n=>!n.IsRead);
        if (!force && badgeCount==unread) return;
        badgeCount=unread;
        urgent = unread > 0;
        string caption = profile.Name + (urgent ? " · " + unread + " unread" : " · desktop reminders");
        tray.Text = caption.Substring(0,Math.Min(63,caption.Length));
        AccessibleDescription = urgent ? "Unread reminder" : "Desktop reminder pet";
        hints.SetToolTip(this,caption);
        tray.Icon = urgent ? waitingIcon : trayIcon ?? SystemIcons.Information;
        if (messagesButton != null) messagesButton.Text = urgent ? "Messages (" + unread + ")" : "Messages";
        UpdatePetRegion();
        RefreshPet();
    }
    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        UpdatePetRegion();
    }
    void UpdatePetRegion() {
        if (profile==null || ClientSize.Width<1 || ClientSize.Height<1 ||
            (petRegionSize==ClientSize && petRegionWaiting==urgent)) return;
        var oldShape = Region; Region = PetArtwork.Shape(ClientRectangle,urgent);
        if (oldShape != null) oldShape.Dispose();
        petRegionSize=ClientSize; petRegionWaiting=urgent;
    }


    long inboxRevision=-1;
    List<ChatEntry> historySnapshot=new List<ChatEntry>();
    List<ChatEntry> periodEntries=new List<ChatEntry>();
    DateTime periodStart, periodEnd, lastHistoryDate;
    DateTime? browsingDate;
    int historyPage;
    string locateMessage;
    const int HistoryPageSize=40;
    bool openingInbox;
    void ResetHistoryView() {
        browsingDate=null; historyPage=0; locateMessage=null;
        SyncInbox();
    }
    void MoveHistoryPeriod(int direction) {
        if (replying) return;
        var live=profile.HistoryAt(DateTime.Now);
        var target=profile.HistoryAt(browsingDate ?? DateTime.Now).Shift(direction);
        if (target.Start>live.Start || target.Start==periodStart) return;
        browsingDate=target.Start==live.Start ? (DateTime?)null : target.Start;
        historyPage=0; locateMessage=null;
        SyncInbox();
    }
    void MoveHistoryPage(int direction) {
        historyPage=Math.Max(0,historyPage+direction);
        RenderNotice();
        if (direction<0) messageThread.AutoScrollPosition=Point.Empty;
    }
    void SyncAfterChat(string messageId) {
        browsingDate=null; historyPage=0; locateMessage=null;
        SyncInbox(messageId);
    }
    bool InHistoryPeriod(DateTime utc) {
        DateTime local=utc.ToLocalTime();
        return local>=periodStart && local<periodEnd;
    }
    void SelectDraft(ConversationChoice selected) {
        string id=selected==null ? null : selected.MessageId;
        if (id==composingFor) return;
        if (composingFor!=null) {
            if (replyBox.TextLength==0) drafts.Remove(composingFor);
            else drafts[composingFor]=replyBox.Text;
        }
        composingFor=id;
        string text;
        replyBox.Text=id!=null && drafts.TryGetValue(id,out text) ? text : "";
        replyBox.SelectionStart=replyBox.TextLength;
    }
    void SyncInbox(string preferred = null) {
        var previous = SelectedConversation;
        string oldId = previous == null ? null : previous.MessageId;
        long version=store.Revision;
        DateTime now=DateTime.Now; lastHistoryDate=now.Date;
        var window=profile.HistoryAt(browsingDate ?? now);
        bool periodChanged=periodStart!=window.Start || periodEnd!=window.End;
        if (periodChanged || version!=inboxRevision) {
            if (version!=inboxRevision) {
                historySnapshot=store.History;
                outstanding.Clear(); outstanding.AddRange(store.Inbox);
            }
            periodStart=window.Start; periodEnd=window.End;
            if (periodChanged) historyPage=0;
            periodEntries=historySnapshot.Where(entry=>InHistoryPeriod(entry.AtUtc)).OrderBy(entry=>entry.AtUtc).ToList();
            inboxRevision=version;
        }
        rebuilding=true;
        try {
            var requested=preferred ?? oldId;
            var pending=outstanding.FirstOrDefault(n=>n.MessageId==requested &&
                (InHistoryPeriod(n.SentUtc) || periodEntries.Any(e=>e.MessageId==requested)));
            var target=pending==null
                ? new ConversationChoice { MessageId=GlobalChat, TaskId=GlobalChat }
                : new ConversationChoice { MessageId=pending.MessageId, TaskId=pending.Id, Pending=true };
            SelectedConversation=target;
            conversationCaption.Text=pending==null ? "Messages" : "Reply to " + pending.Title;
            SelectDraft(target);
        } finally { rebuilding=false; }
        UpdateBadge(); RenderNotice();
    }
    void RenderNotice() {
        if (rebuilding || finish==null || notice.IsDisposed || notice.Disposing || (!notice.Visible && !openingInbox)) return;
        WithPanelDpi(RenderConversation,true);
    }
    sealed class MessageRow {
        public readonly Label Stamp = new Label { UseMnemonic=false };
        public readonly MessageBubble Bubble = new MessageBubble { UseMnemonic=false };
        public ChatEntry Entry;
        public int Top, Bottom, Width, Height;
    }
    List<MessageRow> renderedRows=new List<MessageRow>();
    List<ChatEntry> visibleEntries=new List<ChatEntry>();
    long renderedRevision=-1;
    DateTime renderedStart, renderedEnd;
    int renderedPage=-1, pageCount;
    string renderedId;
    PetTheme renderedTheme;
    static bool SameEntry(ChatEntry a,ChatEntry b) {
        return a!=null && b!=null && a.AtUtc==b.AtUtc && a.FromPet==b.FromPet &&
            a.MessageId==b.MessageId && a.TaskId==b.TaskId && a.Text==b.Text;
    }
    List<ChatEntry> HistoryPage(ConversationChoice current) {
        var entries=periodEntries;
        pageCount=Math.Max(1,(entries.Count+HistoryPageSize-1)/HistoryPageSize);
        if (locateMessage!=null) {
            int at=entries.FindLastIndex(e=>e.MessageId==locateMessage);
            if (at>=0) historyPage=(entries.Count-1-at)/HistoryPageSize;
            locateMessage=null;
        }
        historyPage=Math.Min(historyPage,pageCount-1);
        int end=entries.Count-historyPage*HistoryPageSize;
        int start=Math.Max(0,end-HistoryPageSize);
        return entries.GetRange(start,end-start);
    }
    void RenderConversation() {
        var grid = new ChatGrid(notice.MonitorDpi((int)Math.Round(panelScale*96)));
        var current = SelectedConversation;
        string id=current==null ? null : current.MessageId;
        bool periodChanged=periodStart!=renderedStart || periodEnd!=renderedEnd;
        bool switched=renderedId!=id || periodChanged;
        if (renderedId!=id) historyPage=0;
        bool contentChanged=switched || renderedPage!=historyPage || renderedRevision!=inboxRevision || locateMessage!=null;
        if (contentChanged) visibleEntries=HistoryPage(current);
        switched=switched || renderedPage!=historyPage;
        int oldScroll=-messageThread.AutoScrollPosition.Y;
        bool readToEnd=oldScroll+messageThread.ClientSize.Height>=messageThread.AutoScrollMinSize.Height-grid.Px(4);
        bool canType = current != null && !replying && !busy;
        bool canReply = canType && current.Pending;
        bool actionsVisible = current != null && current.Pending;
        finish.Visible = acknowledge.Visible = snoozeReply.Visible = actionsVisible;
        bool hasPages=pageCount>1;
        moreOptions.Text=optionsOpen ? "Less" : "More";
        conversationCaption.Visible=upcoming.Visible=newReminder.Visible=optionsOpen;
        previousPeriod.Visible=historyRange.Visible=nextPeriod.Visible=optionsOpen;
        olderMessages.Visible=newerMessages.Visible=optionsOpen && hasPages;
        olderMessages.Enabled=historyPage+1<pageCount; newerMessages.Enabled=historyPage>0;
        previousPeriod.Enabled=!replying && periodStart.Year>1;
        nextPeriod.Enabled=!replying && browsingDate.HasValue;
        historyRange.Enabled=!replying;
        if (periodChanged) {
            var last=periodEnd.AddDays(-1);
            historyRange.Text=periodStart.ToString(periodStart.Year==last.Year ? "d MMM" : "d MMM yyyy")+" – "+last.ToString("d MMM yyyy");
        }
        bool geometryChanged=SizeConversation(visibleEntries.Count,actionsVisible,grid,hasPages);
        if (contentChanged) {
            var task = current == null ? null : Get(current.TaskId);
            finish.Text = task != null && task.Submission ? "Mark submitted" : "Done"; finish.AccessibleName = finish.Text;
        }
        finish.Enabled = canReply; acknowledge.Enabled = canReply; snoozeReply.Enabled = canReply;
        replyBox.Enabled = canType; sendReply.Enabled = canType;
        messageStatus.Text = current == null ? "No reminder messages yet" :
            current.Pending ? (replying ? "Reading your reply…" : conversationCaption.Text) :
            current.TaskId == GlobalChat ? "Your desktop companion" : "Replied";
        bool styled=renderedTheme!=theme;
        if (contentChanged || geometryChanged || styled) {
            var displayed=visibleEntries;
            emptyHistory.Visible=displayed.Count==0;
            if (displayed.Count==0) {
                emptyHistory.Text=!browsingDate.HasValue && historySnapshot.Count==0 && current!=null && current.TaskId==GlobalChat
                    ? profile.Greeting() : "No messages in this period.";
            }
            if (geometryChanged || styled || switched || displayed.Count!=renderedRows.Count ||
                displayed.Where((entry,i)=>!SameEntry(renderedRows[i].Entry,entry)).Any()) {
                UpdateRows(displayed,grid,geometryChanged,styled,oldScroll,switched || readToEnd);
            }
            foreach (var row in renderedRows) {
                bool canSelect=ReminderFor(row.Entry)!=null;
                if (row.Bubble.TabStop==canSelect) continue;
                row.Bubble.SetReplyAvailable(canSelect);
                hints.SetToolTip(row.Bubble,canSelect ? "Reply to this reminder" : null);
            }
            renderedRevision=inboxRevision; renderedId=id; renderedTheme=theme;
            renderedStart=periodStart; renderedEnd=periodEnd; renderedPage=historyPage;
        }
        if (geometryChanged) RepaintConversation();
    }
    void UpdateRows(List<ChatEntry> entries,ChatGrid grid,bool geometryChanged,bool styled,int oldScroll,bool followEnd) {
        var anchor=renderedRows.FirstOrDefault(row=>row.Bottom>oldScroll);
        var anchorEntry=anchor==null ? null : anchor.Entry;
        int offset=anchor==null ? 0 : oldScroll-anchor.Top;
        var pool=new List<MessageRow>(renderedRows);
        var next=new MessageRow[entries.Count];
        // Match stable records first so a rolling 40-message window keeps its existing native controls.
        for (int i=0;i<entries.Count;i++) {
            int index=pool.FindIndex(row=>SameEntry(row.Entry,entries[i]));
            if (index>=0) { next[i]=pool[index]; pool.RemoveAt(index); }
        }
        int y=grid.Px(8);
        // WinForms scrolls each child HWND separately. Present a batch after all rows have moved.
        bool batch=messageThread.Visible && messageThread.IsHandleCreated && entries.Count>1;
        if (batch) SendMessageNative(messageThread.Handle,0x000B,IntPtr.Zero,null); // WM_SETREDRAW
        messageThread.SuspendLayout();
        try {
            for (int i=0;i<entries.Count;i++) {
                var row=next[i];
                if (row==null) {
                    if (pool.Count>0) { row=pool[pool.Count-1]; pool.RemoveAt(pool.Count-1); }
                    else {
                        row=new MessageRow();
                        var clickableRow=row;
                        row.Bubble.Click+=delegate {
                            var reminder=ReminderFor(clickableRow.Entry);
                            if (reminder!=null && !replying && !busy) OpenInbox(reminder.MessageId);
                        };
                        messageThread.Controls.Add(row.Stamp); messageThread.Controls.Add(row.Bubble);
                    }
                    next[i]=row;
                }
                ArrangeRow(row,entries[i],y,grid,geometryChanged,styled);
                row.Stamp.TabIndex=i*2; row.Bubble.TabIndex=i*2+1;
                y=row.Bottom;
            }
            foreach (var row in pool) { row.Stamp.Dispose(); row.Bubble.Dispose(); }
            renderedRows=next.ToList();
            messageThread.AutoScrollMinSize=new Size(0,y);
        } finally {
            try {
                messageThread.ResumeLayout(true);
                var kept=followEnd ? null : renderedRows.FirstOrDefault(row=>SameEntry(row.Entry,anchorEntry));
                int scroll=followEnd ? y : kept==null ? 0 : kept.Top+offset;
                messageThread.AutoScrollPosition=new Point(0,Math.Max(0,scroll));
            } finally {
                if (batch) {
                    SendMessageNative(messageThread.Handle,0x000B,new IntPtr(1),null);
                    RedrawWindow(messageThread.Handle,IntPtr.Zero,IntPtr.Zero,0x0001|0x0004|0x0080|0x0400);
                }
            }
        }
    }
    sealed class MessageBubble : Label {
        public const TextFormatFlags LayoutFlags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|
            TextFormatFlags.TextBoxControl|TextFormatFlags.NoPadding;
        public MessageBubble() {
            SetStyle(ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            TabStop=false;
        }
        public void SetReplyAvailable(bool available) {
            SetStyle(ControlStyles.Selectable,available);
            TabStop=available;
            Cursor=available ? Cursors.Hand : Cursors.Default;
            AccessibleRole=available ? AccessibleRole.PushButton : AccessibleRole.StaticText;
            AccessibleDescription=available ? "Reply to this reminder" : null;
        }
        protected override bool IsInputKey(Keys keyData) {
            return (TabStop && (keyData==Keys.Enter || keyData==Keys.Space)) || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e) {
            base.OnKeyDown(e);
            if (TabStop && (e.KeyCode==Keys.Enter || e.KeyCode==Keys.Space)) {
                e.SuppressKeyPress=true;
                OnClick(EventArgs.Empty);
            }
        }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(Parent==null ? SystemColors.Window : Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = BubbleShape(Width,Height))
            using (var fill = new SolidBrush(BackColor)) e.Graphics.FillPath(fill,shape);
            TextRenderer.DrawText(e.Graphics,Text,Font,
                new Rectangle(Padding.Left,Padding.Top,Width-Padding.Horizontal,Height-Padding.Vertical),
                ForeColor,LayoutFlags);
            if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-3,-3),ForeColor,BackColor);
        }
    }
    void ArrangeRow(MessageRow row,ChatEntry entry,int y,ChatGrid grid,bool geometryChanged,bool styled) {
        bool changed=!SameEntry(row.Entry,entry);
        bool pet = entry.FromPet;
        int available = messageThread.Width-grid.Px(25);
        if (changed || geometryChanged) {
            row.Bubble.Padding=new Padding(grid.Px(9),grid.Px(5),grid.Px(9),grid.Px(5));
            int max=Math.Max(1,Math.Min(grid.Px(264),available-grid.Px(42)));
            var measured=TextRenderer.MeasureText(entry.Text,row.Bubble.Font,new Size(max,Int32.MaxValue),MessageBubble.LayoutFlags);
            row.Width=Math.Max(1,Math.Min(max,measured.Width))+row.Bubble.Padding.Horizontal;
            row.Height=Math.Max(grid.Px(28),measured.Height+grid.Px(12));
            row.Stamp.Font=UiFont(8,FontStyle.Regular,grid.Dpi);
        }
        if (changed || styled) {
            row.Bubble.Text=entry.Text; row.Bubble.AccessibleName=entry.Text;
            row.Bubble.BackColor=pet ? theme.Incoming : theme.Outgoing; row.Bubble.ForeColor=theme.Ink;
            row.Stamp.Text=(pet ? profile.Name : "You")+"   "+entry.AtUtc.ToLocalTime().ToString("MMM d, h:mm tt");
            row.Stamp.TextAlign=pet ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight;
            row.Stamp.BackColor=theme.Canvas; row.Stamp.ForeColor=theme.Accent;
        }
        int x=pet ? grid.Px(8) : available-row.Width;
        int screenY=y+messageThread.AutoScrollPosition.Y;
        row.Stamp.SetBounds(pet?x:1,screenY,pet?available:available-1,grid.Px(18));
        row.Bubble.SetBounds(x,screenY+grid.Px(19),row.Width,row.Height);
        row.Top=y; row.Bottom=y+row.Height+grid.Px(29); row.Entry=entry;
    }
    string NudgeMessage(Nudge nudge, TaskItem t) {
        string message=profile.Voice(nudge.Id.StartsWith("test-") ? "test" : nudge.Kind,nudge.Title,
            t != null && t.DeadlineUtc.HasValue ? Time(t.DeadlineUtc.Value) : "",t != null && t.Submission);
        var priority=t==null ? TaskPriority.Normal : TaskPriorities.For(t,nudge.SentUtc);
        return priority<=TaskPriority.Urgent ? priority+" · "+message : message;
    }

    void ShowUpcoming() {
        var current = SelectedConversation;
        if (current != null && !replying)
            AddChatPair(current,"Show my upcoming reminders",Language.ListReminders(store.Items,DateTime.Now));
    }
    void AddChatPair(ConversationChoice current,string words,string answer) {
        try {
            store.Chat(current.MessageId,current.TaskId,words,answer);
            SyncAfterChat(current.MessageId);
        } catch(Exception e) { SetExpression(EyeExpression.Sad); messageStatus.Text = "I couldn’t save that message. " + e.Message; }
    }
    void AnswerQuick(string action,string words) {
        var selected = SelectedConversation;
        if (!replying && selected != null && selected.Pending)
            CompleteReply(selected,words,new Intent { Action=action,Id=selected.TaskId });
    }
    void CompleteReply(ConversationChoice selected,string words,Intent command) {
        try {
            if (!store.Inbox.Any(n=>n.MessageId==selected.MessageId)) { SyncInbox(); return; }
            if (command.Action=="snooze") command.CheckUtc=DateTime.UtcNow.AddMinutes(10);
            CommitCommand(selected,words,command,selected.TaskId,"");
        } catch(Exception e) { SetExpression(EyeExpression.Sad); messageStatus.Text="Reply could not be saved. "+e.Message; }
    }
    async Task SendThreadReply() {
        var selected = SelectedConversation;
        string words = replyBox.Text.Trim();
        if (replying || busy || selected==null || words.Length==0) return;
        replying=true;
        try {
            var sending=SendMessage(words,selected);
            if (!sending.IsCompleted) RenderNotice();
            bool saved=await sending;
            if (saved && !notice.IsDisposed) {
                drafts.Remove(selected.MessageId);
                if (composingFor==selected.MessageId) replyBox.Clear();
            }
        } finally {
            replying=false;
            if (!notice.IsDisposed) {
                RenderNotice();
                if (notice.Visible && notice.Enabled && replyBox.Enabled && Form.ActiveForm==notice) replyBox.Focus();
            }
        }
    }
    Nudge ReminderFor(ChatEntry entry) {
        return entry!=null && entry.FromPet
            ? outstanding.FirstOrDefault(n=>n.MessageId==entry.MessageId && n.SentUtc==entry.AtUtc) : null;
    }
    void ReadVisibleReminders() {
        if (!urgent || !notice.Visible || !notice.ContainsFocus) return;
        var viewed=new HashSet<string>();
        foreach (var row in renderedRows) {
            if(!messageThread.ClientRectangle.IntersectsWith(row.Bubble.Bounds)) continue;
            var reminder=ReminderFor(row.Entry);
            if(reminder!=null && !reminder.IsRead) viewed.Add(reminder.MessageId);
        }
        if(viewed.Count==0) return;
        store.MarkRead(viewed);
        outstanding.Clear(); outstanding.AddRange(store.Inbox);
        UpdateBadge();
    }
    void Poll() {
        if (lastHistoryDate!=DateTime.Today) SyncInbox();
        if (responseExpression != EyeExpression.Neutral && DateTime.UtcNow >= expressionUntil) {
            responseExpression = EyeExpression.Neutral;
            RefreshPet();
        }
        if (DateTime.UtcNow < nextPoll) return;
        try {
            ReadVisibleReminders();
            var due = store.TakeDue(DateTime.UtcNow,n=>NudgeMessage(n,Get(n.Id)));
            if (due.Count == 0) return;
            var selected = SelectedConversation;
            bool showIncoming = notice.Visible && !browsingDate.HasValue && historyPage==0 && !replying && replyBox.TextLength == 0 &&
                (selected == null || !selected.Pending);
            RefreshTasks(focusId); SyncInbox(showIncoming ? due[0].MessageId : null);
            if (banners.Checked) {
                var newest = due[0]; notifiedMessageId = newest.MessageId;
                string text = newest.Text + (due.Count > 1 ? " You have " + due.Count + " new messages." : "");
                CloseAlert();
                alertText=text;
                alertTimer.Interval=1500; alertTimer.Start();
                chimes.Play();
                if(!tray.ShowSilentNotification(profile.Name,text)) AlertTick(this,EventArgs.Empty);
            }
        } catch(Exception e) {
            nextPoll = DateTime.UtcNow.AddMinutes(1);
            Say("I couldn’t check reminders. I’ll retry in a minute. " + e.Message);
        }
    }
}
