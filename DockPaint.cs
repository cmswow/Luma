using System.Drawing.Drawing2D;

internal sealed partial class DesktopDock
{
    static Color C(int rgb,int a=255)=>Color.FromArgb(a,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
    static GraphicsPath Round(float x,float y,float w,float h,float r){
        var p=new GraphicsPath();float d=r*2;
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    static void Box(Graphics g,float x,float y,float w,float h,float r,int top,int bot,int alpha=255){
        using var path=Round(x,y,w,h,r);
        using var paint=new LinearGradientBrush(new RectangleF(x,y,w,h),C(top,alpha),C(bot,alpha),90f);
        g.FillPath(paint,path);
    }
    static void Circle(Graphics g,float x,float y,float d,int color,int a=255){
        using var b=new SolidBrush(C(color,a));g.FillEllipse(b,x,y,d,d);
    }
    static void Poly(Graphics g,int color,params PointF[] pts){
        using var b=new SolidBrush(C(color));g.FillPolygon(b,pts);
    }
    static Pen Stroke(int clr,float size,int alpha=255)=>new(C(clr,alpha),size){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
    void PaintBase(Graphics g,int width,bool side,int cut,Settings style=null){
        var p=style??prefs;
        bool light=p.Theme==1;
        float w=width-14,r=p.Theme switch{1=>31,2=>9,3=>22,_=>15};
        int alpha=p.Opacity*255/100;
        for(int i=6;i>0;i--)Box(g,7-i,11-i,w+2*i,62+2*i,r+i,0x131326,0x070717,13);
        var (top,bot)=p.Theme switch{1=>(0xfffeff,0xc6e5f7),2=>(0x1d2228,0x101418),3=>(0x533776,0x242047),_=>(0x33344e,0x14152e)};
        Box(g,7,7,w,63,r,top,bot,alpha);
        using var edge=Round(7.4f,7.4f,w-.8f,62,Math.Min(30.9f,r));
        using(var pen=Stroke(light?0xffffff:0xe2dcff,light?1.6f:1,light?195:77))g.DrawPath(pen,edge);
        if(p.Theme is 0 or 3){
            using var rim=new GraphicsPath();
            rim.AddArc(7,70-r*2,r*2,r*2,142,-52);
            rim.AddLine(7+r,70,width-7-r,70);rim.AddArc(width-7-2*r,70-2*r,r*2,r*2,90,-52);
            for(int i=5;i>0;i--){using var glow=Stroke(p.Accent,i*2,17);g.DrawPath(glow,rim);}
            using var gold=Stroke(p.Accent,1.4f,222);g.DrawPath(gold,rim);
        }
        if(p.Theme==3){
            for(int j=34;j<width-20;j+=89){
                Circle(g,j,13,1.6f,0xffefef,150);Circle(g,j+4,58,1.7f,0xbee4ff,134);
            }
        }
        if(cut>0||side){
            float x=side?142:22+cut*65;
            using var line=Stroke(light?0x16364e:0xe1defe,1,62);g.DrawLine(line,x,24,x,52);
        }
    }
    void PaintItem(Graphics g,App app,float cx,float hover,bool pressed,Settings style=null,int? demoCount=null,bool demoFront=false){
        var theme=style??prefs;
        bool light=theme.Theme==1;
        int accent=theme.Accent,k=app.Slot,count=demoCount??Count(app);
        int brightness=(((accent>>16)*3+((accent>>8)&255)*6+(accent&255))/10);
        if(light&&brightness>168)accent=ControlPaint.Dark(C(accent),.32f).ToArgb()&0xffffff;
        if(!light&&brightness<95)accent=ControlPaint.Light(C(accent),.52f).ToArgb()&0xffffff;
        bool front=demoCount.HasValue?demoFront:app.Key==foreground;
        var state=g.Save();
        g.TranslateTransform(cx,37);
        float half=k is 12 or 15?35:k>=10?19:25;
        if(front)Box(g,-half,-24,half*2,48,11,accent,accent,40);
        if(hover>.01f||pressed)Box(g,-half,-24,half*2,48,11,light?0x203450:0xffffff,light?0x213557:0xe5deff,pressed?56:(int)(32*hover));
        if(count>0){
            if(front)Box(g,-10,23,20,4,2,accent,accent);
            else{Circle(g,-5,20,10,accent,48);Circle(g,-2.6f,22.4f,5.2f,accent);}
        }
        g.TranslateTransform(0,pressed?1f:-hover*3);
        float z=(k>=10?.70f:1f)*(pressed?.88f:1+hover*.12f);
        g.ScaleTransform(z,z);
        g.TranslateTransform(-16,-16);
        int inkColor=light?0x203450:0xfff6e3;
        using var white=Stroke(inkColor,2.35f);
        switch(k){
            case -1:
                if(app.Key=="more")DrawLabel(g,"+"+overflow.Length,16,16,16,inkColor);
                else DrawProgram(g,app,light);
                break;
            case 0:
                for(int j=0;j<4;j++)Box(g,1.5f+(j%2)*15.4f,1.5f+(j/2)*15.4f,13.6f,13.6f,1,0x80d4ff,0x4393f6);
                break;
            case 1:
                Box(g,2,5,24,19,4,0xeff4ff,0xb7c2dc);
                Box(g,6,9,24,18,4,0x9fb1ff,0x635de0);
                Box(g,8,11,20,14,2,0x485481,0x303963);
                using(var l=Stroke(0xcedbff,1.7f))g.DrawLine(l,18,12,18,24);
                break;
            case 2:
                Box(g,0,3,15,10,3,0xffdf83,0xf7a236);
                Box(g,0,6,32,23,3,0xffc649,0xd77020);
                Box(g,2,9,28,10,2,0xffffed,0xffeab8);
                Box(g,0,12,32,17,3,0xffe07e,0xffb238);
                Box(g,18,22,11,4,1.4f,0x69b4ed,0x386be6);
                break;
            case 3:
                using(var b=new LinearGradientBrush(new Rectangle(0,0,32,32),C(0x5cf0a2),C(0x0787da),140))g.FillEllipse(b,0,0,32,32);
                using(var path=new GraphicsPath()){
                    path.AddBezier(0,17,6,7,21,4,23,14);path.AddBezier(23,14,24,18,17,20,13,16);
                    path.AddBezier(13,16,9,22,23,26,30,20);path.AddBezier(30,20,24,39,1,33,0,17);
                    using var b=new LinearGradientBrush(new Rectangle(0,8,30,24),C(0x0bb8ee),C(0x1e44b6),80);
                    g.FillPath(b,path);
                }
                using(var arc=Stroke(0xb7ffe3,1.2f,180))g.DrawArc(arc,1,1,30,30,220,99);
                break;
            case 4:
                Box(g,2,6,28,22,4,0x78ccff,0x176ce0);
                Poly(g,0xceeaff,new(2,9),new(16,20),new(30,9));
                Poly(g,0x4b9cf2,new(2,10),new(15,20),new(2,26));
                Box(g,0,11,14,15,2,0x3084df,0x104ba5);
                using(var pen=Stroke(0xffffff,1.7f))g.DrawEllipse(pen,3.4f,14.4f,7.2f,8.2f);
                break;
            case 5:
                Box(g,2,3,28,26,5,0xa995fa,0x3f80df);
                Circle(g,19,7,6,0xffda8c);
                Poly(g,0xbde7ff,new(3,23),new(12,13),new(23,26),new(4,26));
                Poly(g,0x3654bc,new(11,27),new(21,17),new(29,25),new(28,27));
                break;
            case 6:
                using(var b=new LinearGradientBrush(new Rectangle(0,0,32,32),C(0xffbb53),C(0xe34586),50f))g.FillEllipse(b,0,0,32,32);
                Circle(g,3,3,26,0x212443);
                Poly(g,0xffca84,new(12,8),new(25,16),new(12,24));
                break;
            case 7:
                Circle(g,0,0,32,0x7779f5);
                using(var p=new GraphicsPath()){
                    p.AddBezier(5,20,5,17,7,11,9,10);
                    p.AddBezier(9,10,13,8,19,8,23,10);p.AddBezier(23,10,25,11,27,17,27,20);
                    p.AddLine(27,20,22,23);p.AddLine(22,23,20,21);p.AddLine(20,21,12,21);
                    p.AddLine(12,21,10,23);p.AddLine(10,23,5,20);
                    g.FillPath(Brushes.White,p);
                }
                Circle(g,10,14,4,0x6864d9);Circle(g,18,14,4,0x6864d9);
                break;
            case 8:
                Box(g,0,3,32,26,4,0xa6b5ca,0x778297);
                Box(g,1.3f,4.3f,29.4f,23.4f,3,0x30364b,0x0e1323);
                using(var pen=Stroke(0xe9e7fa,2.1f)){
                    g.DrawLines(pen,new Point[]{new(7,11),new(12,16),new(7,21)});
                    g.DrawLine(pen,15,21,23,21);
                }
                break;
            case 9:
                var points=new PointF[32];
                for(int n=0;n<32;n++){
                    float a=(n-.5f)*MathF.PI/16,r=n%4<2?15.7f:12f;
                    points[n]=new PointF(16+r*MathF.Cos(a),16+r*MathF.Sin(a));
                }
                Poly(g,0xbfcde1,points);Circle(g,5,5,22,0x97aaca);Circle(g,8,8,16,0x465173);
                Circle(g,10,10,12,0x78c9ff);Circle(g,13,13,6,0x295997);
                break;
            case 13:
                g.DrawLines(white,new Point[]{new(6,21),new(16,11),new(26,21)});
                break;
            case 14:
                for(int j=0;j<8;j++){
                    float angle=j*MathF.PI/4;
                    float x=MathF.Cos(angle),y=MathF.Sin(angle);
                    using var tooth=Stroke(inkColor,4.5f);
                    g.DrawLine(tooth,16+10*x,16+10*y,16+13.5f*x,16+13.5f*y);
                }
                g.DrawEllipse(white,5,5,22,22);
                g.DrawEllipse(white,12,12,8,8);
                break;
            case 15:
                var now=DateTime.Now;
                DrawLabel(g,now.ToString("HH:mm"),16,5.5f,19.5f,inkColor);
                DrawLabel(g,now.ToString("M. d. (ddd)",System.Globalization.CultureInfo.GetCultureInfo("ko-KR")),16,27.5f,14,inkColor);
                break;
            case 10:
                for(int j=0;j<3;j++){
                    float r=8+j*6;g.DrawArc(white,16-r,27-r,r*2,r*2,232,76);
                }
                Circle(g,14,25,4,inkColor);
                if(!connected)g.DrawLine(white,3,3,30,30);
                break;
            case 11:
                Poly(g,inkColor,new(1,12),new(7,12),new(14,6),new(14,26),new(7,20),new(1,20));
                g.DrawArc(white,7,8,16,16,-48,96);g.DrawArc(white,1,2,28,28,-48,96);
                break;
            case 12:
                g.DrawIcon(icon,new Rectangle(-27,2,27,27));
                using(var font=new Font("Segoe UI",17.5f,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var ink=new SolidBrush(C(inkColor)))
                    g.DrawString(fps==0?"PAUSE":bat<0?fps+" FPS":bat+"%",font,ink,0,4);
                break;
        }
        if(count>1){
            string s=count>99?"99+":count.ToString();
            float w=count>9?22:16;
            Box(g,30-w/2,-6,w,16,8,0x101524,0x101524);
            Box(g,31-w/2,-5,w-2,14,7,accent,accent);
            DrawLabel(g,s,30,1.7f,count>99?8:10,Contrast(accent));
        }
        g.Restore(state);
    }
}
