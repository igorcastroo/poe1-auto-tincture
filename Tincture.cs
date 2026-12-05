using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Serialization;

public class Settings {
    public string LastMonitor;
    public int Trigger = 2;
    public int MinDelayMs;
    public int MaxDelayMs=1000;
    public bool UseSecond;
    public bool EnableDiagnostics=true;
}
internal class SlotState {
    public Appearance? Previous;
    public long SentAt;
    public bool Warned;
    int cooldownFrames, recoveryFrames;
    bool sawCooldown;
    public void MarkSent(long now) {
        Latched=true; SentAt=now; Warned=false;
        sawCooldown=false; cooldownFrames=recoveryFrames=0;
    }
    public string UpdateCycle(Appearance appearance) {
        ActiveFrames=appearance==Appearance.Active ? Math.Min(2,ActiveFrames+1) : 0;
        if(!Latched) return null;
        cooldownFrames=appearance==Appearance.Cooldown ? Math.Min(2,cooldownFrames+1) : 0;
        if(cooldownFrames==2) sawCooldown=true;
        recoveryFrames=sawCooldown && appearance==Appearance.Ready ? Math.Min(3,recoveryFrames+1) : 0;
        if(ActiveFrames<2 && recoveryFrames<3) return null;
        Latched=false;
        return ActiveFrames==2 ? "ativação confirmada" : "pronta após recarga; novo uso liberado";
    }
    public void BreakObservation() {
        PressDue=0; ReadyFrames=ActiveFrames=cooldownFrames=recoveryFrames=0;
    }
    public bool Latched;
    public int ReadyFrames, ActiveFrames;
    public long PressDue;
}

internal sealed class SettingSwitch : CheckBox {
    public SettingSwitch() { DoubleBuffered=true; }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        TextRenderer.DrawText(g,Text,Font,ClientRectangle,ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        int x=Width-38, y=(Height-18)/2;
        using(var track=new SolidBrush(Checked ? Color.FromArgb(176,111,36) : Color.DimGray)) {
            g.FillEllipse(track,x,y,18,18);
            g.FillRectangle(track,x+9,y,18,18);
            g.FillEllipse(track,x+18,y,18,18);
        }
        g.FillEllipse(Brushes.Ivory,x+(Checked?20:2),y+2,14,14);
        if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,ClientRectangle,ForeColor,BackColor);
    }
}

public class Tincture : Form {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinctureHUD", "config.xml");
    readonly ComboBox trigger = new ComboBox();
    readonly NumericUpDown minDelay=new NumericUpDown(), maxDelay=new NumericUpDown();
    readonly Label status = new Label();
    readonly Button run = new Button();
    readonly Timer timer = new Timer();
    readonly Stopwatch clock = Stopwatch.StartNew();
    Settings cfg = new Settings();
    readonly CheckBox useSecond = new SettingSwitch();
    readonly CheckBox diagnostics = new SettingSwitch();
    readonly Label[] slots = { new Label(), new Label() };
    readonly int[] detectedSlots={-1,-1};
    readonly byte[] slotKeys=new byte[5];
    SlotState[] states;
    bool running;
    readonly DetectorHud hud = new DetectorHud();
    readonly BeltLog log=new BeltLog();
    bool? hadHud, wasAttacking, hadFocus;
    IntPtr lastWindow;
    Rectangle lastClient, lastArea;
    long retry;
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
    long nextAllowed;

    readonly Random random = new Random();

    public Tincture() {
        Text = "Tincture • PoE 1";
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(510, 419);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        Font = new Font("Segoe UI", 11);
        BackColor=Color.FromArgb(29,27,25);
        ForeColor=Color.FromArgb(247,238,218);
        Icon=Icon.ExtractAssociatedIcon(typeof(Tincture).Assembly.Location);
        var logo=Icon.ToBitmap();
        Disposed+=delegate { logo.Dispose(); };
        Controls.Add(new PictureBox { Image=logo, SizeMode=PictureBoxSizeMode.Zoom, Bounds=new Rectangle(20,17,48,48) });
        var title=new Label { Text="Tincture HUD", Font=new Font(Font.FontFamily,19,FontStyle.Bold), Bounds=new Rectangle(78,10,340,38) };
        Controls.Add(title);
        LabelAt("Path of Exile 1",80,47,250,24);
        try { using (var f = File.OpenRead(path)) cfg = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(f); }
        catch (Exception) { cfg = new Settings(); }
        LabelAt("Slots detectados",22,91,150,28);
        for(int i=0;i<slots.Length;i++) {
            var label=slots[i];
            label.SetBounds(207+i*145,84,136,32);
            label.TextAlign=ContentAlignment.MiddleCenter;
            label.BackColor=Color.FromArgb(57,43,29);
            label.ForeColor=Color.Wheat;
            label.Font=new Font("Segoe UI Semibold",11);
            Controls.Add(label);
        }
        DisplaySlots(-1,-1);
        LabelAt("Ativar durante o ataque com",22,148,224,28);
        Choice(trigger,260,144,227,new string[]{"W","Botão direito","W ou botão direito"},cfg.Trigger);
        trigger.FlatStyle=FlatStyle.Flat;
        trigger.BackColor=Color.FromArgb(62,57,50);
        trigger.ForeColor=ForeColor;
        useSecond.Text="Usar também a tincture B"; useSecond.SetBounds(22,186,465,30);
        useSecond.Checked=cfg.UseSecond; Controls.Add(useSecond);
        useSecond.CheckedChanged+=delegate { cfg.UseSecond=useSecond.Checked; DisplaySlots(-1,-1); Save(); };
        LabelAt("Intervalo entre teclas (ms)",22,228,220,28);
        cfg.MaxDelayMs=Math.Max(0,Math.Min(1000,cfg.MaxDelayMs));
        cfg.MinDelayMs=Math.Max(0,Math.Min(cfg.MaxDelayMs,cfg.MinDelayMs));
        DelayField(minDelay,260,cfg.MinDelayMs,"Intervalo mínimo");
        LabelAt("a",360,228,20,28);
        DelayField(maxDelay,393,cfg.MaxDelayMs,"Intervalo máximo");
        minDelay.Maximum=cfg.MaxDelayMs;
        maxDelay.Minimum=cfg.MinDelayMs;
        minDelay.ValueChanged+=delegate { cfg.MinDelayMs=(int)minDelay.Value; maxDelay.Minimum=minDelay.Value; Save(); };
        maxDelay.ValueChanged+=delegate { cfg.MaxDelayMs=(int)maxDelay.Value; minDelay.Maximum=maxDelay.Value; Save(); };
        diagnostics.Text="Gravar log e prints"; diagnostics.SetBounds(22,269,465,30);
        diagnostics.Checked=cfg.EnableDiagnostics; Controls.Add(diagnostics);
        diagnostics.CheckedChanged+=delegate { cfg.EnableDiagnostics=diagnostics.Checked; Save(); };
        run.SetBounds(22,319,224,42);
        run.FlatStyle=FlatStyle.Flat;
        run.FlatAppearance.BorderSize=0;
        run.BackColor=Color.FromArgb(239,167,66);
        run.ForeColor=Color.FromArgb(35,26,16);
        run.Font=new Font("Segoe UI Semibold",11);
        run.Text = "Iniciar";
        run.Click += delegate {
            if (running) { Stop("Pausado."); return; }
            StartMonitoring();
        };
        Controls.Add(run);
        var folder=new Button(); folder.SetBounds(262,319,225,42); folder.Text="Abrir diagnóstico";
        folder.FlatStyle=FlatStyle.Flat;
        folder.FlatAppearance.BorderColor=Color.FromArgb(110,99,83);
        folder.Click+=delegate { Directory.CreateDirectory(log.Folder); Process.Start("explorer.exe", "\"" +log.Folder+ "\""); };
        Controls.Add(folder);
        FormClosed+=delegate { timer.Dispose(); log.Close(); };
        status.SetBounds(22,374,380,40); Controls.Add(status);
        LabelAt("F8  Pausar",411,374,85,28);
        trigger.SelectedIndexChanged += delegate { cfg.Trigger = trigger.SelectedIndex; Save(); };
        timer.Interval = 80; timer.Tick += delegate { try { Tick(); } catch (Exception e) { Stop(e.Message); } }; timer.Start();
        Shown+=delegate { StartMonitoring(); };
    }
    protected override void OnLoad(EventArgs e) {
        base.OnLoad(e);
        Screen monitor = Array.Find(Screen.AllScreens, s => s.DeviceName == cfg.LastMonitor);
        Rectangle area = (monitor ?? Screen.PrimaryScreen).WorkingArea;
        Location = new Point(area.Left + Math.Max(0, (area.Width - Width) / 2),
                             area.Top + Math.Max(0, (area.Height - Height) / 2));
    }
    protected override void OnFormClosed(FormClosedEventArgs e) {
        Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        string monitor = Screen.FromRectangle(bounds).DeviceName;
        if(cfg.LastMonitor != monitor) {
            cfg.LastMonitor = monitor;
            try { Save(); }
            catch(IOException error) { Debug.WriteLine(error); }
            catch(UnauthorizedAccessException error) { Debug.WriteLine(error); }
        }
        base.OnFormClosed(e);
    }
    void DelayField(NumericUpDown field,int x,int value,string name) {
        field.Maximum=1000; field.Value=value; field.AccessibleName=name;
        field.SetBounds(x,224,94,30); Controls.Add(field);
    }
    string SlotText(string name,int current,int previous,int other) {
        if(current>=0) return name+" · Slot "+(current+1);
        if(running && previous>=0 && previous!=other) return name+" · Último slot "+(previous+1);
        return running ? name+" · Procurando" : name+" · —";
    }
    void DisplaySlots(int first,int second) {
        slots[0].Text=SlotText("A",first,detectedSlots[0],second);
        slots[1].Visible=cfg.UseSecond;
        slots[1].Text=SlotText("B",second,detectedSlots[1],first);
    }
    void StartMonitoring() {
        try { LoadKeys(); if(cfg.EnableDiagnostics) log.Start(cfg); }
        catch(Exception e) { Stop(e.Message); return; }
        detectedSlots[0]=detectedSlots[1]=-1;
        diagnostics.Enabled=useSecond.Enabled=trigger.Enabled=false;
        hadHud=wasAttacking=hadFocus=null;
        running=true;
        lastWindow=IntPtr.Zero;
        nextAllowed=0;
        ResetCapture(true);
        run.Text="Pausar";
        status.Text="Monitoramento ativo. Aguardando ataque no PoE 1.";
    }
    void LabelAt(string s,int x,int y,int w,int h) { var l=new Label(); l.Text=s; l.SetBounds(x,y,w,h); Controls.Add(l); }
    void Choice(ComboBox b,int x,int y,int w,string[] items,int selected) { b.DropDownStyle=ComboBoxStyle.DropDownList; b.Items.AddRange(items); b.SetBounds(x,y,w,30); b.SelectedIndex=Math.Max(0,Math.Min(selected,items.Length-1)); Controls.Add(b); }
    void Save() {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (var f=File.Create(path)) new XmlSerializer(typeof(Settings)).Serialize(f,cfg);
    }
    static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000)!=0; }
    void LoadKeys() {
        string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "My Games","Path of Exile","production_Config.ini");
        Array.Clear(slotKeys,0,slotKeys.Length);
        if(!File.Exists(file)) throw new IOException("Configuração de teclas do PoE 1 não encontrada.");
        foreach(string line in File.ReadLines(file)) {
            var match=System.Text.RegularExpressions.Regex.Match(line,@"^use_flask_in_slot([1-5])\s*=\s*(\d+)\s*$");
            byte key;
            if(match.Success && byte.TryParse(match.Groups[2].Value,out key) && key>6 && key<255)
                slotKeys[int.Parse(match.Groups[1].Value)-1]=key;
        }
    }
    static bool GameFocused() {
        int pid; GetWindowThreadProcessId(GetForegroundWindow(),out pid);
        try { using(var p=Process.GetProcessById(pid)) {
            return System.Text.RegularExpressions.Regex.IsMatch(p.ProcessName, @"^PathOfExile(?:_x64)?(?:Steam|_EGS)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }} catch (ArgumentException) { return false; }
    }
    void Stop(string message) {
        running=false;
        DisplaySlots(-1,-1);
        try { log.Note(message); } catch(IOException) { }
        finally { log.Close(); }
        run.Text="Iniciar"; diagnostics.Enabled=useSecond.Enabled=trigger.Enabled=true;
        status.Text=message;
    }
    void ResetCapture(bool resetSlots) {
        hud.Reset();
        retry=0;
        hadHud=null;
        if(resetSlots) {
            detectedSlots[0]=detectedSlots[1]=-1;
            states=new SlotState[]{new SlotState(),new SlotState()};
        } else {
            foreach(var state in states) state.BreakObservation();
        }
        DisplaySlots(-1,-1);
    }
    bool TryCapture(Rectangle area,Bitmap frame) {
        try {
            using(var g=Graphics.FromImage(frame)) g.CopyFromScreen(area.Location,Point.Empty,area.Size);
            return true;
        } catch(Win32Exception error) {
            if(hadHud!=false) log.Note("Captura indisponível: "+error.Message);
            ResetCapture(true);
            hadHud=false;
            retry=clock.ElapsedMilliseconds+250;
            status.Text="Aguardando a imagem do PoE 1.";
            return false;
        }
    }
    void Tick() {
        if(!running) return;
        if(Down(119)) { Stop("Pausado com F8."); return; }
        bool focus=GameFocused();
        if(hadFocus!=focus) {
            hadFocus=focus;
            log.Note(focus ? "Jogo em foco" : "Aguardando foco no jogo");
            if(focus) ResetCapture(false);
        }
        if(!focus) {
            foreach(var state in states) state.BreakObservation();
            return;
        }
        bool attacking=(cfg.Trigger!=1 && Down(87)) || (cfg.Trigger!=0 && Down(2));
        if(wasAttacking!=attacking) { wasAttacking=attacking; log.Note(attacking?"Ataque pressionado":"Ataque solto"); }
        IntPtr window=GetForegroundWindow();
        Rect r; Point origin=Point.Empty;
        if(!GetClientRect(window,out r) || !ClientToScreen(window,ref origin)) return;
        int height=r.Bottom-r.Top, width=r.Right-r.Left;
        var client=new Rectangle(origin.X,origin.Y,width,height);
        var area=Rectangle.Intersect(new Rectangle(origin.X,origin.Y+height-Math.Min(height,320),
            Math.Min(width,Math.Min(1900,Math.Max(540,height))),Math.Min(height,320)),
            SystemInformation.VirtualScreen);
        if(window!=lastWindow || client!=lastClient || area!=lastArea) {
            lastWindow=window; lastClient=client; lastArea=area;
            ResetCapture(true);
            status.Text="Procurando a barra após a mudança de janela.";
        }
        if(area.Width<100 || area.Height<60 || (!hud.Located && clock.ElapsedMilliseconds<retry)) return;
        using(var frame=new Bitmap(area.Width,area.Height)) {
            if(!TryCapture(area,frame)) return;
            if(!hud.Visible(frame)) {
                DisplaySlots(-1,-1);
                foreach(var state in states) state.BreakObservation();
                hud.Reset();
                if(clock.ElapsedMilliseconds<retry) return;
                retry=clock.ElapsedMilliseconds+1200;
                if(!hud.Locate(frame)) {
                    if(hadHud!=false) log.Note("Barra não localizada | cliente "+width+"x"+height+" | captura "+area.Width+"x"+area.Height);
                    hadHud=false; status.Text="Procurando a barra de slots do PoE 1."; return;
                }
            }
            if(!GameFocused()) return;
            if(hadHud!=true) {
                hadHud=true;
                log.Note("Barra localizada "+hud.BeltBounds(frame.Size));
                status.Text="Monitoramento ativo. Aguardando ataque no PoE 1.";
            }
            int first=hud.FindItem(frame,0);
            int second=cfg.UseSecond ? hud.FindItem(frame,1) : -1;
            if(first>=0 && first==second) first=second=-1;
            DisplaySlots(first,second);
            TrackSlot(0,first,attacking,frame);
            if(cfg.UseSecond) TrackSlot(1,second,attacking,frame);
        }
    }
    void TrackSlot(int item,int slotIndex,bool attacking,Bitmap frame) {
        if(slotIndex<0) {
            states[item].BreakObservation();
            return;
        }
        if(detectedSlots[item]!=slotIndex) {
            detectedSlots[item]=slotIndex;
            states[item]=new SlotState();
            log.Note("Tincture "+(item==0?"A":"B")+" localizada no slot "+(slotIndex+1));
        }
        Observe(slotIndex,states[item],attacking,frame);
    }
    void Observe(int slotIndex, SlotState state, bool attacking,Bitmap frame) {
        Appearance appearance=hud.Read(frame,slotIndex);
        string slotName="Slot "+(slotIndex+1)+" ";
        if(state.Previous!=appearance) {
            state.Previous=appearance; log.Event(slotName+appearance,frame,hud);
        }
        string cycle=state.UpdateCycle(appearance);
        if(cycle!=null) log.Event(slotName+cycle,frame,hud);
        if(state.Latched && state.ActiveFrames<2 && !state.Warned && clock.ElapsedMilliseconds-state.SentAt>=1500) {
            state.Warned=true; log.Event(slotName+"sem confirmação visual após 1,5 s",frame,hud);
        }
        bool ready=appearance==Appearance.Ready;
        state.ReadyFrames=ready ? Math.Min(3,state.ReadyFrames+1) : 0;
        if(!attacking || state.ReadyFrames<3 || state.Latched) { state.PressDue=0; return; }
        long now=clock.ElapsedMilliseconds;
        if(state.PressDue==0) state.PressDue=now+random.Next(150,401);
        if(now<state.PressDue || now<nextAllowed || !GameFocused()) return;
        state.PressDue=0;
        byte key=slotKeys[slotIndex];
        if(key==0) { status.Text=slotName+"sem tecla simples na configuração do PoE."; return; }
        keybd_event(key,0,0,UIntPtr.Zero); keybd_event(key,0,2,UIntPtr.Zero);
        state.MarkSent(clock.ElapsedMilliseconds);
        nextAllowed=clock.ElapsedMilliseconds+random.Next(cfg.MinDelayMs,cfg.MaxDelayMs+1);
        log.Event(slotName+"tecla enviada ("+(Keys)key+")",frame,hud);
        status.Text="Tecla enviada. Aguardando confirmação visual da ativação.";
    }
    [STAThread] public static void Main() {
        SetProcessDPIAware();
        new TinctureApplication().Run(Environment.GetCommandLineArgs());
    }
}

internal sealed class TinctureApplication : Microsoft.VisualBasic.ApplicationServices.WindowsFormsApplicationBase {
    public TinctureApplication() {
        IsSingleInstance=true;
        EnableVisualStyles=true;
    }
    protected override void OnCreateMainForm() {
        MainForm=new Tincture();
    }
    protected override void OnStartupNextInstance(Microsoft.VisualBasic.ApplicationServices.StartupNextInstanceEventArgs e) {
        base.OnStartupNextInstance(e);
        if(MainForm.WindowState==FormWindowState.Minimized) MainForm.WindowState=FormWindowState.Normal;
        e.BringToForeground=true;
        MainForm.Activate();
    }
}
