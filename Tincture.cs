using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Serialization;

public class SlotSettings {
    public int Slot, X, Y;
    public byte[] Ready, Active;
    public int BarX, BarY;
    public byte[] EmptyBar;
}
public class Settings : SlotSettings {
    public Settings() { Slot=1; }
    public int Trigger = 2;
    public bool UseSecond;
    public bool AutoSlots=true;
    public bool EnableDiagnostics=true;
    public SlotSettings Second = new SlotSettings { Slot = 2 };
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

public class Tincture : Form {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinctureHUD", "config.xml");
    readonly ComboBox trigger = new ComboBox(), slot = new ComboBox();
    readonly Label status = new Label();
    readonly Button run = new Button();
    readonly Timer timer = new Timer();
    readonly Stopwatch clock = Stopwatch.StartNew();
    Settings cfg = new Settings();
    readonly ComboBox profile = new ComboBox();
    readonly CheckBox useSecond = new CheckBox();
    readonly CheckBox autoSlots = new CheckBox();
    readonly CheckBox diagnostics = new CheckBox();
    readonly int[] detectedSlots={-1,-1};
    readonly byte[] slotKeys=new byte[5];
    SlotSettings Selected { get { return profile.SelectedIndex==1 ? cfg.Second : cfg; } }
    SlotState[] states;
    bool running;
    readonly DetectorHud hud = new DetectorHud();
    readonly BeltLog log=new BeltLog();
    bool? hadHud, wasAttacking, hadFocus;
    Rectangle lastArea;
    long retry;
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
    long nextAllowed;

    readonly Random random = new Random();

    public Tincture() {
        Text = "Tincture • PoE 1";
        ClientSize = new Size(510, 300);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        Font = new Font("Segoe UI", 10);
        try { using (var f = File.OpenRead(path)) cfg = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(f); }
        catch (Exception) { cfg = new Settings(); }
        LabelAt("Ativar durante o ataque com", 18, 16, 245, 25);
        LabelAt("Slot da tincture", 279, 16, 195, 25);
        Choice(trigger, 18, 44, 245, new string[]{"W","Botão direito","W ou botão direito"}, cfg.Trigger);
        Choice(slot, 279, 44, 195, new string[]{"1","2","3","4","5"}, cfg.Slot);
        LabelAt("Editar",18,91,62,28);
        Choice(profile,82,91,145,new string[]{"Tincture A","Tincture B"},0);
        useSecond.Text="Usar também a tincture B"; useSecond.SetBounds(244,91,248,30);
        useSecond.Checked=cfg.UseSecond; Controls.Add(useSecond);
        useSecond.CheckedChanged+=delegate { cfg.UseSecond=useSecond.Checked; Save(); };
        profile.SelectedIndexChanged+=delegate { slot.SelectedIndex=Selected.Slot; };
        autoSlots.Text="Encontrar as tinctures na barra"; autoSlots.SetBounds(18,130,460,28);
        autoSlots.Checked=cfg.AutoSlots; Controls.Add(autoSlots);
        autoSlots.CheckedChanged+=delegate { cfg.AutoSlots=autoSlots.Checked; slot.Enabled=profile.Enabled=!cfg.AutoSlots; Save(); };
        diagnostics.Text="Gravar log e prints"; diagnostics.SetBounds(18,157,460,25);
        diagnostics.Checked=cfg.EnableDiagnostics; Controls.Add(diagnostics);
        diagnostics.CheckedChanged+=delegate { cfg.EnableDiagnostics=diagnostics.Checked; Save(); };
        slot.Enabled=profile.Enabled=!cfg.AutoSlots;
        run.SetBounds(18,199,215,34);
        run.Text = "Iniciar";
        run.Click += delegate {
            if (running) { Stop("Pausado."); return; }
            if (!cfg.AutoSlots && cfg.UseSecond && cfg.Slot==cfg.Second.Slot) { status.Text="Escolha slots diferentes para A e B."; return; }
            try { LoadKeys(); if(cfg.EnableDiagnostics) log.Start(cfg); }
            catch(Exception e) { status.Text=e.Message; return; }
            detectedSlots[0]=detectedSlots[1]=-1;
            diagnostics.Enabled=autoSlots.Enabled=false;
            hadHud=wasAttacking=hadFocus=null;
            running = true; hud.Reset(); retry=0; states=new SlotState[]{new SlotState(),new SlotState()};
            useSecond.Enabled=profile.Enabled=false;
            run.Text = "Pausar"; trigger.Enabled = slot.Enabled = false;
            status.Text = "Aguardando ataque no PoE 1. F8 pausa.";
        };
        Controls.Add(run);
        var folder=new Button(); folder.SetBounds(250,199,225,34); folder.Text="Abrir diagnóstico";
        folder.Click+=delegate { Directory.CreateDirectory(log.Folder); Process.Start("explorer.exe", "\"" +log.Folder+ "\""); };
        Controls.Add(folder);
        FormClosed+=delegate { log.Close(); };
        status.SetBounds(18, 241, 476, 50); Controls.Add(status);
        status.Text = "Detecção automática. F8 pausa.";
        trigger.SelectedIndexChanged += delegate { cfg.Trigger = trigger.SelectedIndex; Save(); };
        slot.SelectedIndexChanged += delegate { var item=Selected; if(item.Slot==slot.SelectedIndex)return; item.Slot = slot.SelectedIndex; item.Ready = item.Active = item.EmptyBar = null; Save(); status.Text = "Slot salvo."; };
        timer.Interval = 80; timer.Tick += delegate { try { Tick(); } catch (Exception e) { Stop(e.Message); } }; timer.Start();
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
        try { log.Note(message); } catch(IOException) { }
        finally { log.Close(); }
        run.Text="Iniciar"; diagnostics.Enabled=autoSlots.Enabled=useSecond.Enabled=trigger.Enabled=true;
        profile.Enabled=slot.Enabled=!cfg.AutoSlots; status.Text=message;
    }
    void Tick() {
        if(!running) return;
        if(Down(119)) { Stop("Pausado com F8."); return; }
        bool focus=GameFocused();
        if(hadFocus!=focus) { hadFocus=focus; log.Note(focus ? "Jogo em foco" : "Aguardando foco no jogo"); }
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
        var area=new Rectangle(origin.X,origin.Y+height-Math.Min(height,320),
            Math.Min(width,Math.Min(1900,Math.Max(540,height))),Math.Min(height,320));
        if(area!=lastArea) { hud.Reset(); retry=0; lastArea=area; }
        if(area.Width<100 || area.Height<60 || (!hud.Located && clock.ElapsedMilliseconds<retry)) return;
        using(var frame=new Bitmap(area.Width,area.Height)) {
            using(var g=Graphics.FromImage(frame)) g.CopyFromScreen(area.Location,Point.Empty,area.Size);
            if(!hud.Visible(frame)) {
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
            if(hadHud!=true) { hadHud=true; log.Note("Barra localizada "+hud.BeltBounds(frame.Size)); }
            int first=cfg.AutoSlots ? hud.FindItem(frame,0) : cfg.Slot;
            int second=cfg.UseSecond ? (cfg.AutoSlots ? hud.FindItem(frame,1) : cfg.Second.Slot) : -1;
            if(first>=0 && first==second) first=second=-1;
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
        nextAllowed=clock.ElapsedMilliseconds+random.Next(350,701);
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
