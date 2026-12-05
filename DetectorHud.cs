using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

internal enum Appearance { Unknown, Ready, Active, Cooldown }

// The landmark is the Menu label and the stationary belt frame in the supplied HUD.
internal sealed class DetectorHud {
    const int OriginX=229, OriginY=235;
    readonly Point[] landmarks;
    readonly Color[] colors;
    readonly Color[,] itemColors=new Color[2,80];
    readonly Color[,] fullscreenItemColors=new Color[2,80];
    readonly Color[,] brightFullscreenItemColors=new Color[2,80];
    readonly Color[,] windowedItemColors=new Color[2,80];
    readonly bool hasDisplayReferences;
    readonly Point[] framePoints;
    readonly Color[] frameColors;
    int anchorX,anchorY;
    double scale;
    public bool Located { get { return scale>0; } }
    public Rectangle BeltBounds(Size size) {
        if(!Located) return Rectangle.Empty;
        var belt=Rectangle.FromLTRB(anchorX+Scaled(50,scale),anchorY-Scaled(78,scale),
            anchorX+Scaled(262,scale),anchorY+Scaled(29,scale));
        return Rectangle.Intersect(new Rectangle(Point.Empty,size),belt);
    }
    public void Reset() { scale=0; }
    public DetectorHud() {
        var points=new System.Collections.Generic.List<Point>();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("belt.png"))
        using(var bmp=new Bitmap(stream)) {
            for(int x=226;x<=262;x+=3) for(int y=232;y<=241;y+=2)
                points.Add(new Point(x,y));
            foreach(int x in new int[]{281,322,365,409,450,480})
                foreach(int y in new int[]{158,161,164}) points.Add(new Point(x,y));
            landmarks=points.ToArray();
            colors=Array.ConvertAll(landmarks,p=>bmp.GetPixel(p.X,p.Y));
        }
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("items.png"))
        using(var bmp=new Bitmap(stream)) {
            var frame=new System.Collections.Generic.List<Point>();
            for(int divider=0;divider<5;divider++) {
                int left=divider*42;
                for(int x=left+2;x<=left+36;x+=3)
                    for(int y=11;y<=27;y+=4) frame.Add(new Point(x,y));
            }
            framePoints=frame.ToArray();
            frameColors=Array.ConvertAll(framePoints,p=>bmp.GetPixel(p.X,p.Y));
            LoadItemColors(bmp,itemColors);
        }
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("display-items.png")) {
            if(stream!=null) {
                using(var bmp=new Bitmap(stream)) {
                    LoadItemColors(bmp,fullscreenItemColors);
                    LoadItemColors(bmp,brightFullscreenItemColors,80);
                    LoadItemColors(bmp,windowedItemColors,160);
                }
                hasDisplayReferences=true;
            }
        }
    }
    static void LoadItemColors(Bitmap bmp,Color[,] sample,int yOffset=0) {
        for(int item=0;item<2;item++) {
            int i=0;
            for(int y=42;y<=72;y+=2)
                for(int x=58;x<=74;x+=4)
                    sample[item,i++]=bmp.GetPixel(x+42*item,y+yOffset);
        }
    }
    static int Scaled(int v,double s) { return (int)Math.Round(v*s); }
    static int Diff(Color a,Color b) {
        return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
    }
    static bool IsMenuGold(int red,int green,int blue) {
        return red>=150 && green>=105 && red-green>=30 && green-blue>=55;
    }
    double Score(Bitmap b,int x,int y,double s,double limit) {
        if(x+Scaled(252,s)>=b.Width || y-Scaled(78,s)<0 ||
           x-Scaled(4,s)<0 || y+Scaled(25,s)>=b.Height) return double.MaxValue;
        int total=0;
        for(int i=0;i<colors.Length;i++) {
            Point p=landmarks[i];
            total+=Diff(colors[i],b.GetPixel(x+Scaled(p.X-OriginX,s),y+Scaled(p.Y-OriginY,s)));
            if(total>limit*colors.Length) return double.MaxValue;
        }
        return (double)total/colors.Length;
    }
    public bool Locate(Bitmap b) {
        if(Visible(b)) return true;
        Reset();
        // Try the belt frame independently of the Menu text at its standard layout.
        double frameBest=34;
        for(int step=10;step<=50;step++) {
            double s=step*.05;
            int nominalX=Scaled(231,s), nominalY=b.Height-Scaled(30,s);
            for(int dy=-4;dy<=4;dy++) for(int dx=-6;dx<=6;dx++) {
                double error=FrameScore(b,nominalX+dx,nominalY+dy,s,frameBest);
                if(error>=frameBest) continue;
                frameBest=error; anchorX=nominalX+dx; anchorY=nominalY+dy; scale=s;
                if(error<1) return true;
            }
        }
        if(Located) return true;
        // Scan for one letter-colored pixel before verifying the full label and frame.
        var candidates=new System.Collections.Generic.List<Point>();
        var data=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try {
            byte[] row=new byte[b.Width*4];
            for(int y=Math.Max(0,b.Height-160);y<b.Height-10;y++) {
                Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                for(int x=2;x<b.Width-120;x++) {
                    int j=x*4;
                    if(IsMenuGold(row[j+2],row[j+1],row[j]))
                        candidates.Add(new Point(x,y));
                }
            }
        } finally { b.UnlockBits(data); }
        double best=62;
        foreach(Point p in candidates) {
            for(int step=50;step<=250;step+=2) {
                double s=step*.01;
                // The menu is near the bottom edge, with an offset proportional to HUD scale.
                if(Math.Abs(b.Height-p.Y-30*s)>8) continue;
                double score=Score(b,p.X,p.Y,s,best);
                if(score>=best) continue;
                best=score; anchorX=p.X; anchorY=p.Y; scale=s;
                if(best<1) return true;
            }
        }
        return Located;
    }
    public bool Visible(Bitmap b) {
        return Located && (FrameScore(b,anchorX,anchorY,scale,42)<42 ||
            Score(b,anchorX,anchorY,scale,80)<80);
    }
    double FrameScore(Bitmap b,int x,int y,double s,double limit) {
        if(x+Scaled(261,s)>=b.Width || x<0 || y-Scaled(78,s)<0 || y+Scaled(25,s)>=b.Height)
            return double.MaxValue;
        int total=0;
        for(int i=0;i<framePoints.Length;i++) {
            Point p=framePoints[i];
            total+=Diff(frameColors[i],b.GetPixel(x+Scaled(p.X+50,s),y+Scaled(p.Y-78,s)));
            if(total>limit*framePoints.Length) return double.MaxValue;
        }
        return (double)total/framePoints.Length;
    }
    Color At(Bitmap b,int slot,int x,int y) {
        // 42 px per slot in the reference image. Coordinates below use slot 2.
        int px=anchorX+Scaled(x-OriginX+(slot-1)*42,scale);
        int py=anchorY+Scaled(y-OriginY,scale);
        return px<0 || py<0 || px>=b.Width || py>=b.Height ? Color.Magenta : b.GetPixel(px,py);
    }
    public Appearance Read(Bitmap b,int slot) {
        int gold=0,dark=0,empty=0,upperEmpty=0,scaledEmpty=0;
        // The dark part of the rightmost slot's cooldown strip starts three pixels farther right.
        int stripEnd=slot==4 ? 342 : 339;
        int stripTop=scale>1.05 ? 256 : 257;
        for(int y=stripTop;y<=260;y++) for(int x=332;x<=stripEnd;x++) {
            Color c=At(b,slot,x,y);
            if(c.R>210 && c.G>185 && c.B<210 && c.R>c.B+25) return Appearance.Cooldown;
            // The left edge and bottom row pick up changing background colors.
            if(x>=stripEnd-2 && c.R<80 && c.G<80 && c.B<90) {
                if(y==258 || y==259) empty++;
                if(y==257 || y==258) upperEmpty++;
                if(y<=257) scaledEmpty++;
            }
        }
        for(int x=-14;x<=14;x++) {
            int y=176+(int)Math.Round(x*x*.024);
            for(int dy=-2;dy<=2;dy++) {
                Color c=At(b,slot,347+x,y+dy);
                if(c.R>120 && c.R>1.4*c.G && c.G>1.5*c.B) gold++;
                if(c.R<65 && c.G<65 && c.B<65) dark++;
            }
        }
        if(gold>=15) return Appearance.Active;
        return gold<5 && dark>=85 && (empty>=5 || upperEmpty==6 || scaledEmpty==6) ? Appearance.Ready : Appearance.Unknown;
    }
    public int FindItem(Bitmap frame,int item) {
        double best=100, second=double.MaxValue;
        int match=-1;
        Color[,] displayColors=scale>1.05 ? fullscreenItemColors : windowedItemColors;
        bool compareBrightFullscreen=hasDisplayReferences && scale>1.05;
        for(int slot=0;slot<5;slot++) {
            double score=double.MaxValue;
            for(int dy=-2;dy<=2;dy++) for(int dx=-2;dx<=2;dx++) {
                int i=0, sum=0, displaySum=0, brightFullscreenSum=0;
                for(int y=42;y<=72;y+=2)
                    for(int x=58;x<=74;x+=4) {
                        Color pixel=At(frame,slot,281+x+dx,157+y+dy);
                        sum+=Diff(itemColors[item,i],pixel);
                        if(hasDisplayReferences) displaySum+=Diff(displayColors[item,i],pixel);
                        if(compareBrightFullscreen) brightFullscreenSum+=Diff(brightFullscreenItemColors[item,i],pixel);
                        i++;
                    }
                if(hasDisplayReferences) sum=Math.Min(sum,displaySum);
                if(compareBrightFullscreen) sum=Math.Min(sum,brightFullscreenSum);
                score=Math.Min(score,sum/80.0);
            }
            if(score<best) { second=best; best=score; match=slot; }
            else second=Math.Min(second,score);
        }
        return second-best>=15 ? match : -1;
    }
}
