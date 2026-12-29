using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

internal sealed class StationArt:IDisposable
{
    public const int SignW=318,SignH=160,WeatherW=249,WeatherH=59;
    readonly Bitmap sunset=new(168,168);
    public StationArt(){
        using var g=Graphics.FromImage(sunset);
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.Clear(C(0x303458));
        try{
            using var image=Image.FromFile(Path.Combine(AppContext.BaseDirectory,"Web","coast.png"));
            g.DrawImage(image,new Rectangle(0,0,168,168),new Rectangle(205,508,603,603),GraphicsUnit.Pixel);
        }catch{}
    }
    Bitmap moon;
    Bitmap Moon(){
        if(moon!=null)return moon;
        moon=new Bitmap(168,168);
        using var g=Graphics.FromImage(moon);
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.Clear(C(0x17274f));
        try{
            using var image=Image.FromFile(Path.Combine(AppContext.BaseDirectory,"Web","pier.png"));
            g.DrawImage(image,new Rectangle(0,0,168,168),new Rectangle(1190,330,560,560),GraphicsUnit.Pixel);
        }catch{}
        return moon;
    }
    public void Dispose(){sunset.Dispose();moon?.Dispose();}
    static Color C(int c,int a=255)=>Color.FromArgb(a,c>>16,(c>>8)&255,c&255);
    static Pen Line(int color,float w,int a=255)=>new(C(color,a),w){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
    static GraphicsPath PathBox(float x,float y,float w,float h,float r){
        var p=new GraphicsPath();float d=r*2;
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    static void Box(Graphics g,float x,float y,float w,float h,float r,int hi,int lo,int a=255){
        using var rect=PathBox(x,y,w,h,r);
        using var brush=new LinearGradientBrush(new RectangleF(x,y,w,h),C(hi,a),C(lo,a),88);
        g.FillPath(brush,rect);
    }
    static void Disc(Graphics g,float cx,float cy,float r,int fill,int a=255){
        using var b=new SolidBrush(C(fill,a));g.FillEllipse(b,cx-r,cy-r,2*r,2*r);
    }
    static void Caption(Graphics g,string title,float x,float y,float width,float size,int color,bool bold=false,int opacity=255){
        using var font=new Font("Malgun Gothic",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        using var style=new StringFormat(StringFormat.GenericTypographic){FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter,LineAlignment=StringAlignment.Center};
        using var ink=new SolidBrush(C(color,opacity));
        g.DrawString(title,font,ink,new RectangleF(x,y-size*.88f,width,size*1.76f),style);
    }
    static Bitmap Surface(int w,int h,float scale,out Graphics g){
        var bmp=new Bitmap((int)Math.Round(w*scale),(int)Math.Round(h*scale),PixelFormat.Format32bppPArgb);
        g=Graphics.FromImage(bmp);g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        return bmp;
    }
    static void Stud(Graphics g,float x,float y){
        Disc(g,x,y,1.75f,0x0c0b16);Disc(g,x,y-.35f,1.08f,0x94725c);Disc(g,x-.2f,y-.7f,.54f,0xe6bd91);
    }
    public int Theme {get;set;}
    public int Accent {get;set;}=0xffc577;

    static readonly float[] Wave={1,1.5f,2.8f,1.7f,4.6f,3.2f,4,6.5f,3,5,7,9,4,7,12,8,6,8.8f,5,2.6f,3,4.6f,2,1.7f,1};
    static int Mix(int from,int to,int amount){
        int Channel(int shift)=>(((from>>shift)&255)*(100-amount)+((to>>shift)&255)*amount+50)/100;
        return (Channel(16)<<16)|(Channel(8)<<8)|Channel(0);
    }
    static double Luminance(int rgb){
        static double Linear(int c){
            double s=(c&255)/255d;
            return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);
        }
        return .2126*Linear(rgb>>16)+.7152*Linear(rgb>>8)+.0722*Linear(rgb);
    }
    // Reserve readable foreground colors even if the selected accent matches the panel.
    int PointColor(int theme){
        int raw=Accent&0xffffff;
        bool light=theme==1;
        int limit=light?0x0c253f:0xffffff;
        for(int t=0;t<100;t+=8){
            int color=Mix(raw,limit,t);
            double y=Luminance(color);
            if(light?y<=.15:y>=(theme==3?.47:.36))return color;
        }
        return limit;
    }
    static void Outline(Graphics g,float x,float y,float w,float h,float r,int color,int alpha,float width=1){
        using var border=PathBox(x,y,w,h,r);
        using var pen=Line(color,width,alpha);
        g.DrawPath(pen,border);
    }
    static void Spark(Graphics g,float x,float y,float r,int color){
        using var b=new SolidBrush(C(color,209));
        g.FillPolygon(b,new PointF[]{
            new(x,y-r),new(x+.18f*r,y-.21f*r),new(x+.75f*r,y),new(x+.18f*r,y+.21f*r),
            new(x,y+r),new(x-.18f*r,y+.21f*r),new(x-.75f*r,y),new(x-.18f*r,y-.21f*r)});
    }
    static void Panel(Graphics g,int theme,int accent,bool weather,bool hover=false){
        float x=weather?1:9,y=weather?2.5f:50,w=weather?218:300,h=weather?54:99;
        float r=theme==1?h*.5f:theme==2?5:weather?15:23;
        if(!weather){
            for(int i=4;i>=1;i--)Box(g,x-i,y+2-i,w+2*i,h+2*i,r+i,0x100d23,0x100d23,12);
        }
        if(theme==1){
            Box(g,x,y,w,h,r,0xffffff,0xe3eff9,hover?245:227);
            Outline(g,x,y,w,h,r,0xffffff,245,1.2f);
            if(weather)Disc(g,26,29,20,accent,23);
            else{
                Disc(g,56,100,38,0xffffff,172);
                Disc(g,56,100,36,accent,32);
                Box(g,111,108,166,32,16,0xffffff,0xfbfdff,175);
                Outline(g,111,108,166,32,16,0xffffff,240);
            }
        }else if(theme==2){
            Box(g,x,y,w,h,r,0x191c21,0x191c21,249);
            Outline(g,x,y,w,h,r,0xe8edff,42);
            using var rule=new Pen(C(accent,189),1.4f);
            if(weather)g.DrawLine(rule,48,13,48,45);
            else{
                g.DrawLine(rule,24,56,88,56);
                using var hair=new Pen(C(0xe8edff,42),1);
                g.DrawLine(hair,101,109,292,109);
            }
        }else{
            using var shape=PathBox(x,y,w,h,r);
            using var colors=new LinearGradientBrush(new RectangleF(x,y,w,h),C(0x1f214f,246),C(0x572d71,241),17f);
            colors.InterpolationColors=new ColorBlend{
                Colors=new[]{C(0x1e254f,246),C(0x372461,246),C(0x593075,242),C(0x2a2052,246)},
                Positions=new[]{0f,.46f,.79f,1f}
            };
            g.FillPath(colors,shape);
            Outline(g,x,y,w,h,r,0xefccff,120);
            if(weather){
                Spark(g,44,12,3.3f,0xffeaff);
                Disc(g,9,41,1.1f,accent,229);
                Disc(g,200,15,1.4f,0xffeaff,204);
            }else{
                Spark(g,282,118,4.8f,0xffeaff);
                Spark(g,95,65,3.4f,accent);
                Spark(g,234,63,3.3f,0xe2dbff);
                Disc(g,292,112,1,accent,215);Disc(g,286,68,1.2f,0xffeaff,193);
                Disc(g,268,130,1.1f,0xe8d9ff,210);Disc(g,104,136,1.1f,accent,221);
                Disc(g,186,60,.94f,0xffeaff,211);
            }
        }
        if(hover)Outline(g,x+.7f,y+.7f,w-1.4f,h-1.4f,r-.7f,accent,161,1.5f);
    }
    static void Tilt(Graphics g){
        g.TranslateTransform(159,99);g.RotateTransform(-1.55f);g.TranslateTransform(-159,-99);
    }
    // A painted board already has its own rods and hangs straight.
    static void Sign(Graphics g,bool board){
        if(!board)foreach(var x in new[]{51,254}){
            int from=x==51?23:12;
            Box(g,x-4,from,8,64-from,1,0x281c22,0x191725);
            using(var edge=Line(0xb97e4f,.8f,133))g.DrawLine(edge,x+3.4f,from+1,x+3.4f,53);
            Box(g,x-8,from-1,16,6,1,0x4b3131,0x171321);
            Stud(g,x,from+1.6f);
        }

        if(!board)Tilt(g);
        if(!board)for(int i=7;i>0;i--)Box(g,10-i,54-i,298+2*i,96+2*i,6+i,0x27192c,0x2f1623,12);
        Box(g,9,50,300,99,6,0xc17f50,0x41272b);
        Box(g,9.8f,50.9f,298.4f,97.6f,5.2f,0x191321,0x0b0c17);
        Box(g,13,54,292,91.3f,3.4f,0x242338,0x171727);
        using(var light=Line(0xffc585,.8f,90))g.DrawLine(light,16,55,302,55);
        using(var edge=Line(0xffba70,.8f,64))g.DrawLine(edge,16,144,302,144);
        if(!board)foreach(int x in new[]{51,254}){
            Box(g,x-8,48,16,10,1,0x492e2d,0x131321);Stud(g,x,53);
        }
        foreach(float x in new[]{17,301})foreach(float y in new[]{59,140})Stud(g,x,y);
    }
    void Cover(Graphics g,StationMedia song,int theme,int accent,bool hover,bool pressed,bool board){
        float radius=theme switch{1=>31.5f,3=>13f,_=>2f};
        if(theme==0)Box(g,23,67,66,66,3,0x080819,0x654439);
        var clip=g.Save();
        using var crop=PathBox(24.5f,68.5f,63,63,radius);
        g.SetClip(crop);
        g.DrawImage(song.Cover??(board?Moon():sunset),new RectangleF(24.5f,68.5f,63,63));
        if(hover){
            using var scrim=new SolidBrush(C(0x101127,pressed?222:186));
            g.FillRectangle(scrim,24,68,64,64);
            Caption(g,"음악 열기",30,100,56,11,theme==0?0xffefce:0xffffff,true);
        }
        g.Restore(clip);
        if(theme!=0){
            using var border=Line(hover?accent:0xffffff,theme==1?1.8f:1,hover?240:theme==1?255:99);
            g.DrawPath(border,crop);
        }
    }
    static void Visualizer(Graphics g,int theme,int accent,float phase){
        // Decorative visualizer, driven by transport state, never by microphone capture.
        bool classic=theme==0&&accent==0xffc577;
        using var glow=Line(classic?0xff902f:accent,theme==3?5.6f:4.2f,theme==3?55:34);
        using var bar=Line(classic?0xffc16c:accent,theme==1?2.1f:1.52f,242);
        if(theme==2)bar.StartCap=bar.EndCap=LineCap.Flat;
        int dot=classic?0xffedb4:Mix(accent,0xffffff,53);
        using var point=new SolidBrush(C(dot));
        for(int j=0;j<Wave.Length;j++){
            float x=215+j*3.08f;
            float a=Wave[j]*(phase>0?.73f+.28f*MathF.Sin(phase+j*.54f)+.12f*MathF.Sin(phase*2+j*.8f):1f);
            if(theme==1){
                g.DrawLine(bar,x,87-a,x,87+a);
            }else if(theme==2){
                if(j%2==0)g.DrawLine(bar,x,96-1.8f*a,x,97);
            }else{
                g.DrawLine(glow,x,87-a,x,87+a);
                g.DrawLine(bar,x,87-a,x,87+a);
                g.FillEllipse(point,x-.8f,87-.8f,1.6f,1.6f);
            }
        }
    }
    static void Transport(Graphics g,StationMedia song,int theme,int accent,int hover,int press){
        bool classic=theme==0&&accent==0xffc577;
        for(int i=0;i<3;i++){
            float x=142+52*i,y=124;
            bool enabled=i==0?song.CanPrev:i==1?song.CanPlay:song.CanNext;
            bool hot=hover==i&&enabled,down=press==i&&enabled;
            var bs=g.Save();g.TranslateTransform(x,y);
            if(hot&&theme==2)Box(g,-17,-12,34,24,3,accent,accent,down?75:36);
            else if(hot)Disc(g,0,0,15,classic?0xffca77:accent,down?77:38);
            float z=down?.88f:hot?1.08f:1f;g.ScaleTransform(z,z);
            int ink=theme switch{1=>0x132e47,2=>i==1?accent:0xe7eef1,3=>0xf9edff,_=>classic?0xffe4ad:Mix(accent,0xffffff,42)};
            if(theme==0&&enabled)
                for(int n=4;n>0;n--)Disc(g,0,0,4+n*2,classic?0xff9c47:accent,8);
            if((theme==1||theme==3)&&i==1&&enabled){
                if(theme==3){
                    Disc(g,0,0,16,accent,47);
                    Disc(g,0,0,14,accent,81);
                }
                Disc(g,0,0,13,accent);
                ink=theme==1?0xffffff:0x20153c;
            }
            int opacity=enabled?255:142;
            using var brush=new SolidBrush(C(ink,opacity));
            if(i==1){
                if(song.Playing){
                    Box(g,-6,-7,4,14,1,classic?0xffefd2:ink,classic?0xffda93:ink,opacity);
                    Box(g,2,-7,4,14,1,classic?0xffefd2:ink,classic?0xffda93:ink,opacity);
                }else g.FillPolygon(brush,new PointF[]{new(-4.8f,-7.5f),new(7.7f,0),new(-4.8f,7.5f)});
            }else{
                if(i==0)g.ScaleTransform(-1,1);
                if(theme==2){
                    g.FillRectangle(brush,5,-6,2,12);
                    g.FillPolygon(brush,new PointF[]{new(-6,-6),new(4.5f,0),new(-6,6)});
                }else for(int t=-7;t<=0;t+=7)
                    g.FillPolygon(brush,new PointF[]{new(t,-5.4f),new(t+7.7f,0),new(t,5.4f)});
            }
            g.Restore(bs);
        }
    }
    // Only the bars animate. Restore their pixels from the unanimated panel,
    // including the glow and the classic sign's small rotation.
    public void DrawWave(Graphics g,Bitmap panel,float scale,float phase,bool board=false){
        var state=g.Save();
        try{
            g.SetClip(Rectangle.FromLTRB((int)(205*scale)-2,(int)(62*scale)-2,
                (int)(300*scale)+3,(int)(107*scale)+3));
            g.CompositingMode=CompositingMode.SourceCopy;
            g.DrawImageUnscaled(panel,0,0);
            g.CompositingMode=CompositingMode.SourceOver;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(scale,scale);
            int theme=Theme is >=1 and <=3?Theme:0;
            if(theme==0&&!board)Tilt(g);
            Visualizer(g,theme,PointColor(theme),phase);
        }finally{g.Restore(state);}
    }
    public Bitmap Music(StationMedia song,float scale,int hover=-1,int press=-1,float phase=0,bool board=false)
        =>DrawMusic(song,scale,hover,press,phase,board);
    public Bitmap MusicPanel(StationMedia song,float scale,int hover,int press,bool board)
        =>DrawMusic(song,scale,hover,press,null,board);
    Bitmap DrawMusic(StationMedia song,float scale,int hover,int press,float? phase,bool board){
        var bmp=Surface(SignW,SignH,scale,out var canvas);
        using var g=canvas;
        int theme=Theme is >=1 and <=3?Theme:0,accent=PointColor(theme);
        var state=g.Save();
        if(theme==0)Sign(g,board);
        else Panel(g,theme,accent,false);
        Cover(g,song,theme,accent,hover==3,press==3,board);
        int ink=theme switch{1=>0x102b45,2=>0xf6f8fa,3=>0xfff7ff,_=>0xffedce};
        int secondary=theme switch{1=>0x364f68,2=>0xbec6cb,3=>0xe6d7f9,_=>0xe5ccb1};
        Caption(g,song.Title,101,78,111,15,ink,true);
        Caption(g,song.Error??song.Artist,102,98,110,11.6f,secondary);
        if(phase.HasValue)Visualizer(g,theme,accent,phase.Value);
        Transport(g,song,theme,accent,hover,press);
        g.Restore(state);
        return bmp;
    }
    public Bitmap Weather(float scale,int city,StationWeather.Reading value,string status,bool hover){
        var bmp=Surface(WeatherW,WeatherH,scale,out var canvas);
        using var g=canvas;
        using(var hit=new SolidBrush(Color.FromArgb(1,20,20,20)))g.FillRectangle(hit,0,2,220,55);
        var name=StationWeather.Cities[city].Name;
        string temp=value==null?"—":Math.Round(value.Celsius,MidpointRounding.AwayFromZero).ToString("0",System.Globalization.CultureInfo.InvariantCulture).Replace("-0","0")+"°C";
        int code=value?.Code??3;
        int theme=Theme is >=1 and <=3?Theme:0,accent=PointColor(theme);
        if(theme!=0)Panel(g,theme,accent,true,hover);
        using var ink=Line(theme==0?0xfff4df:accent,theme==2?1.8f:2.1f);
        using var shade=Line(0x18213a,3.7f,115);
        for(int pass=theme==0?0:1;pass<2;pass++){
            var p=pass==0?shade:ink;
            var snap=g.Save();
            if(theme==0)g.TranslateTransform(2,pass==0?2:1);
            else{
                g.TranslateTransform(theme==2?8:10,10);
                g.ScaleTransform(.82f,.82f);
            }
            if(code<=2){
                var a=g.Save();
                if(code==0)g.TranslateTransform(-8,6);
                if(value?.Day==true){
                    g.DrawEllipse(p,20,8,14,14);
                    for(float i=0;i<6.28f;i+=MathF.PI/4)
                        g.DrawLine(p,27+9.8f*MathF.Cos(i),15+9.8f*MathF.Sin(i),27+12*MathF.Cos(i),15+12*MathF.Sin(i));
                }else{
                    using var cres=new GraphicsPath();
                    cres.AddBezier(17,17,15,10,22,5,27,5);cres.AddBezier(27,5,22,13,29,19,37,17);
                    cres.AddBezier(37,17,36,23,31,25,27,25);
                    if(code==0)cres.AddBezier(27,25,20,25,17,22,17,17);
                    g.DrawPath(p,cres);
                }
                g.Restore(a);
            }
            if(code!=0){
                using var cloud=new GraphicsPath();
                cloud.AddBezier(8,33,0,33,0,21,8,21);cloud.AddBezier(8,21,8,9,25,9,27,21);
                cloud.AddBezier(27,21,36,20,37,33,28,33);cloud.AddLine(28,33,8,33);g.DrawPath(p,cloud);
                if(code>=95)g.DrawLines(p,new PointF[]{new(19,34),new(15,39),new(21,39),new(17,45)});
                else if(code>=51)for(int j=0;j<3;j++){
                    int x=11+j*8;
                    if(code is 71 or 73 or 75 or 77 or 85 or 86)g.DrawEllipse(p,x-1,38,1.4f,1.4f);
                    else g.DrawLine(p,x,37,x-2,41);
                }
                else if(code==45||code==48)g.DrawLine(p,8,38,28,38);
            }
            g.Restore(snap);
        }
        if(theme==0){
            Caption(g,name,56,23.8f,64,19,0x24324c,false,168);
            Caption(g,temp,115,23.8f,90,20,0x24324c,false,168);
        }
        int text=theme switch {1=>0x102b45,2=>0xf1f6f8,3=>0xfff7ff,_=>0xfff6e5};
        int note=theme switch {1=>0x334d67,2=>0xc0cacc,3=>0xe9dcff,_=>0xfff4de};
        float row=theme==0?22.7f:21.5f,sub=theme==0?46:42;
        Caption(g,name,56,row,64,19,text,theme==1);
        Caption(g,temp,115,row,90,20,text,theme==3);
        string detail=status.Length>0?status:value==null?"":StationWeather.Description(code);
        if(hover&&value!=null&&status.Length==0)detail+="  "+value.Observed.ToOffset(TimeSpan.FromHours(9)).ToString("HH:mm");
        if(detail.Length>0)Caption(g,detail,56,sub,86,theme==0?11.5f:11f,note);
        Caption(g,"Open-Meteo ↗",144,sub,100,theme==0?10.5f:10f,theme!=0&&hover?accent:note,false,theme==0&&!hover?192:255);
        return bmp;
    }
}
