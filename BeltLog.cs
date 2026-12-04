using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

internal sealed class BeltLog {
    readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TinctureHUD","Diagnosticos");
    string session;
    StreamWriter writer;
    int pictures;
    public string Folder { get { return session ?? root; } }
    public void Start(Settings cfg) {
        Close();
        session=Path.Combine(root,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
        Directory.CreateDirectory(session);
        writer=new StreamWriter(Path.Combine(session,"eventos.txt"),false,Encoding.UTF8);
        writer.AutoFlush=true; pictures=0;
        Note("Início | A="+(cfg.Slot+1)+" | B="+(cfg.UseSecond?(cfg.Second.Slot+1).ToString():"desabilitada")+" | ataque="+new string[]{"W","botão direito","W ou botão direito"}[cfg.Trigger]);
    }
    public void Note(string message) {
        if(writer!=null) writer.WriteLine(DateTimeOffset.Now.ToString("O")+" | "+message);
    }
    public void Event(string message,Bitmap frame,DetectorHud hud) {
        if(writer==null) return;
        Rectangle belt=hud.BeltBounds(frame.Size);
        if(pictures<100 && belt.Width>0 && belt.Height>0) {
            string name=(++pictures).ToString("000")+".png";
            using(var crop=frame.Clone(belt,PixelFormat.Format32bppArgb))
                crop.Save(Path.Combine(session,name),ImageFormat.Png);
            message+=" | "+name;
            if(pictures==100) message+=" | limite de imagens atingido";
        }
        Note(message);
    }
    public void Close() {
        if(writer==null) return;
        writer.Dispose(); writer=null;
    }
}
