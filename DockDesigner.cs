using System.Drawing.Drawing2D;

internal sealed partial class DesktopDock
{
    sealed class Canvas:Panel {public Canvas(){DoubleBuffered=true;}}
    sealed class Designer:Form
    {
        readonly DesktopDock dock;
        readonly Preview sample=new();
        readonly ListBox list=new(){DrawMode=DrawMode.OwnerDrawFixed,BorderStyle=BorderStyle.None,IntegralHeight=false,AccessibleName="고정 앱 순서"};
        readonly Canvas preview=new();
        readonly List<App> pins;
        public IEnumerable<App> DraftIcons=>pins;
        readonly Button[] styles=new Button[4];
        readonly Button up,down,remove,color;
        readonly Label sizeValue,opacityValue;
        readonly TrackBar size,opacity;
        readonly Label count;
        readonly Label empty;
        ContextMenuStrip addMenu;
        Settings draft;
        CheckBox Option(string title,int x,int width,bool value,Action<bool> change){
            var b=Put(new CheckBox{Text=title,FlatStyle=FlatStyle.Flat,Font=heavy,ForeColor=C(0xe7e8fc),
                BackColor=C(0x22243a),TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.Hand,
                Padding=new Padding(Px(12),0,0,0),Checked=value,AccessibleName=title},x,534,width,42);
            b.CheckedChanged+=(_,_)=>change(b.Checked);
            return b;
        }
        readonly Font heading=new("Malgun Gothic",11,FontStyle.Bold);
        readonly Font heavy=new("Malgun Gothic",9.5f,FontStyle.Bold);
        readonly Font body=new("Malgun Gothic",9.5f);
        readonly float scale;
        int Px(int n)=>(int)Math.Round(n*scale);
        T Put<T>(T c,int x,int y,int w,int h) where T:Control{
            c.SetBounds(Px(x),Px(y),Px(w),Px(h));Controls.Add(c);return c;
        }
        Label Note(string label,int x,int y,int w,bool bold=false){
            return Put(new Label{Text=label,Font=bold?heading:body,ForeColor=C(bold?0xf5f4ff:0xbabdd0),TextAlign=ContentAlignment.MiddleLeft},x,y,w,28);
        }
        Button Btn(string text,int x,int y,int w,int h,Action click,bool primary=false){
            var b=Put(new Button{Text=text,FlatStyle=FlatStyle.Flat,Font=heavy,Cursor=Cursors.Hand,BackColor=C(primary?0xffcf91:0x2b2d41),ForeColor=C(primary?0x272136:0xf1efff),UseVisualStyleBackColor=false},x,y,w,h);
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=C(primary?0xffdfb2:0x46475e);
            b.Click+=(_,_)=>click();return b;
        }
        TrackBar Range(int x,int y,int min,int max,int value,string label){
            return Put(new TrackBar{Minimum=min,Maximum=max,Value=value,TickStyle=TickStyle.None,SmallChange=1,LargeChange=5,AutoSize=false,AccessibleName=label,BackColor=BackColor},x,y,242,32);
        }
        public Designer(DesktopDock dock){
            this.dock=dock;draft=dock.prefs;pins=draft.Pins.ToList();
            Text="Luma   •   독 편집 및 테마";Icon=dock.icon;AccessibleName=Text;
            StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=false;
            BackColor=C(0x171827);ForeColor=C(0xf3f3ff);Font=body;DoubleBuffered=true;
            var r=Screen.PrimaryScreen.WorkingArea;
            scale=Math.Min(DeviceDpi/96f,Math.Min((r.Width-24)/820f,(r.Height-58)/654f));
            ClientSize=new(Px(820),Px(654));
            Put(preview,0,0,820,212);
            preview.Paint+=(_,e)=>sample.Render(dock,e.Graphics,draft,preview.Width,preview.Height);
            Note("고정 앱",26,227,95,true);
            count=Note("",116,227,104);
            var add=Btn("＋ 앱 추가",287,225,100,32,()=>{});
            add.Click+=(_,_)=>AddMenu(add);
            Put(list,26,268,361,202);
            list.ItemHeight=Px(40);list.BackColor=C(0x202235);list.ForeColor=ForeColor;
            empty=Note("‘＋ 앱 추가’에서 자주 쓰는 앱을 골라 보세요.",31,352,351);
            empty.TextAlign=ContentAlignment.MiddleCenter;empty.BackColor=list.BackColor;empty.BringToFront();
            list.DrawItem+=DrawRow;list.SelectedIndexChanged+=(_,_)=>Buttons();
            list.KeyDown+=(_,e)=>{
                if(e.KeyCode==Keys.Delete){Delete();e.Handled=true;}
                if(e.Control&&e.KeyCode is Keys.Up or Keys.Down){MovePin(e.KeyCode==Keys.Up?-1:1);e.Handled=true;}
            };
            up=Btn("↑ 위로",26,482,89,32,()=>MovePin(-1));
            down=Btn("↓ 아래로",122,482,94,32,()=>MovePin(1));
            remove=Btn("고정 해제",223,482,90,32,Delete);
            Btn("초기화",320,482,67,32,()=>{draft=draft with{Order=null};pins.Clear();pins.AddRange(dock.DefaultSettings().Pins);RefreshPins(0);});
            Note("테마",427,227,84,true);
            Note("예시 미리보기",677,227,117).TextAlign=ContentAlignment.MiddleRight;
            for(int i=0;i<4;i++){
                int k=i,x=i==0?427:538+86*(i-1);
                styles[i]=Btn(titles[i],x,268,i==0?104:81,46,()=>ChooseTheme(k));
            }
            Note("강조색",427,333,72);
            int[] swatches=[0xffc577,0xfe8ba8,0xd7a3ff,0x9ac9ff,0x75e5c1,0x1466a6];
            for(int i=0;i<swatches.Length;i++){
                int rgb=swatches[i];
                var swatch=Btn("",502+31*i,335,25,25,()=>ChangeAccent(rgb));
                swatch.AccessibleName="강조색 "+rgb.ToString("X6");
                swatch.BackColor=C(rgb);swatch.FlatAppearance.MouseOverBackColor=ControlPaint.Light(C(rgb));
            }
            color=Btn("",696,331,98,33,PickColor);
            color.AccessibleName="사용자 지정 강조색";
            Note("독 크기",427,388,76);Note("불투명도",427,442,80);
            sizeValue=Note("",747,388,58);opacityValue=Note("",747,442,58);
            size=Range(502,391,75,125,draft.Size,"독 크기");opacity=Range(502,445,45,100,draft.Opacity,"독 불투명도");
            size.ValueChanged+=(_,_)=>{draft=draft with{Size=size.Value};RefreshStyle();};
            opacity.ValueChanged+=(_,_)=>{draft=draft with{Opacity=opacity.Value};RefreshStyle();};
            Btn("테마 초기화",686,482,108,32,()=>{ChooseTheme(0);size.Value=100;opacity.Value=88;});
            var auto=Option("가장자리에서 자동 숨김",212,239,draft.SideAutoHide,v=>draft=draft with{SideAutoHide=v});
            auto.Enabled=draft.SideEnabled;
            Option("사이드 독 표시",26,180,draft.SideEnabled,v=>{draft=draft with{SideEnabled=v};auto.Enabled=v;});
            Option("하단 바를 다른 창 위에 표시",457,337,draft.AboveApps,v=>draft=draft with{AboveApps=v});
            Note("아이콘을 끌어 옮기면 각 독에 순서가 저장됩니다.",26,601,530);
            CancelButton=Btn("취소",590,596,94,40,Close);
            AcceptButton=Btn("저장",694,596,100,40,()=>{
                if(dock.Commit(draft with{Order=ReorderPins(draft.Order,draft.Pins)}))Close();
            },true);
            RefreshPins(0);RefreshStyle();
        }
        void ChooseTheme(int k){draft=draft with{Theme=k,Accent=accents[k]};RefreshStyle();}
        void ChangeAccent(int rgb){draft=draft with{Accent=rgb};RefreshStyle();}
        void PickColor(){
            using var picker=new ColorDialog{FullOpen=true,Color=C(draft.Accent)};
            if(picker.ShowDialog(this)==DialogResult.OK)ChangeAccent(picker.Color.ToArgb()&0xffffff);
        }
        void RefreshStyle(){
            for(int i=0;i<styles.Length;i++){
                var b=styles[i];
                b.BackColor=C(i switch{1=>0xd6edf8,2=>0x101416,3=>0x50396e,_=>0x30314c});
                b.ForeColor=C(i==1?0x163650:0xf7f5ff);
                b.FlatAppearance.MouseOverBackColor=ControlPaint.Light(b.BackColor,.14f);
                b.FlatAppearance.BorderColor=C(i==1?0x2678b1:accents[i]);
                b.FlatAppearance.BorderSize=i==draft.Theme?Math.Max(2,Px(2)):0;
                b.AccessibleDescription=i==draft.Theme?"선택됨":null;
            }
            color.Text="#"+draft.Accent.ToString("X6");color.BackColor=C(draft.Accent);color.ForeColor=C(Contrast(draft.Accent));
            color.FlatAppearance.MouseOverBackColor=ControlPaint.Light(color.BackColor,.1f);
            sizeValue.Text=draft.Size+"%";opacityValue.Text=draft.Opacity+"%";
            preview.Invalidate();
        }
        void RefreshPins(int selected){
            draft=draft with{Pins=pins.ToArray()};
            list.BeginUpdate();list.Items.Clear();
            foreach(var a in pins)list.Items.Add(a.Label);
            if(pins.Count>0)list.SelectedIndex=Math.Clamp(selected,0,pins.Count-1);
            list.EndUpdate();
            count.Text=pins.Count+"개";
            empty.Visible=pins.Count==0;
            dock.SyncIcons(pins.Concat(dock.running).Concat(dock.prefs.Pins));
            Buttons();preview.Invalidate();
        }
        void Buttons(){
            int i=list.SelectedIndex;
            up.Enabled=i>0;down.Enabled=i>=0&&i+1<pins.Count;remove.Enabled=i>=0;
        }
        void DrawRow(object sender,DrawItemEventArgs e){
            if(e.Index<0||e.Index>=pins.Count)return;
            var a=pins[e.Index];var g=e.Graphics;
            var rec=e.Bounds;
            bool sel=(e.State&DrawItemState.Selected)!=0;
            using var brush=new SolidBrush(C(sel?0x3a3a59:0x212335));
            g.FillRectangle(brush,rec);
            if(sel){using var line=new SolidBrush(C(0xffcf91));g.FillRectangle(line,0,rec.Y,Px(3),rec.Height);}
            var s=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            float z=rec.Height/61f;
            g.TranslateTransform(Px(27),rec.Top+rec.Height*.5f-z*37);g.ScaleTransform(z,z);
            dock.PaintItem(g,a,0,0,false,draft,0);g.Restore(s);
            TextRenderer.DrawText(g,a.Label,body,new Rectangle(Px(54),rec.Top,rec.Width-Px(64),rec.Height),ForeColor,
                TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
        }
        void MovePin(int by){
            int i=list.SelectedIndex,j=i+by;
            if(i<0||j<0||j>=pins.Count)return;
            (pins[i],pins[j])=(pins[j],pins[i]);RefreshPins(j);
        }
        void Delete(){
            int i=list.SelectedIndex;
            if(i<0)return;
            pins.RemoveAt(i);RefreshPins(i);
        }
        void Add(App app){
            int i=pins.FindIndex(a=>a.Key==app.Key);
            if(i<0){i=pins.Count;pins.Add(app);}
            RefreshPins(i);list.Focus();
        }
        void Browse(){
            using var dlg=new OpenFileDialog{Title="독에 추가할 앱 선택",Filter="앱 또는 바로 가기|*.exe;*.lnk",CheckFileExists=true,DereferenceLinks=false,RestoreDirectory=true};
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            var app=dock.SideFile(dlg.FileName);
            if(app==null){MessageBox.Show(this,"이 PC의 실행 파일(.exe)이나 해당 파일의 바로 가기를 골라 주세요.","Luma");return;}
            Add(app);
        }
        void AddMenu(Button button){
            dock.Scan();
            addMenu?.Dispose();var m=addMenu=new ContextMenuStrip{ShowImageMargin=false};
            m.Items.Add("설치된 앱 검색…",null,(_,_)=>dock.OpenLauncher(button.PointToScreen(Point.Empty),Add));
            m.Items.Add("실행 파일 또는 바로 가기…",null,(_,_)=>Browse());
            var choices=dock.running.Concat(Enumerable.Range(0,10).Select(dock.BuiltIn)).DistinctBy(a=>a.Key)
                .Where(a=>a.Launchable&&!pins.Any(p=>p.Key==a.Key)).ToArray();
            foreach(bool running in new[]{true,false}){
                var group=choices.Where(a=>(dock.Count(a)>0)==running).ToArray();
                if(group.Length==0)continue;
                m.Items.Add(new ToolStripSeparator());m.Items.Add(running?"실행 중인 앱":"기본 항목").Enabled=false;
                foreach(var app in group)m.Items.Add(Escape(app.Label),null,(_,_)=>Add(app));
            }
            m.Show(button,new Point(0,button.Height));
        }
        protected override void Dispose(bool disposing){
            if(disposing){sample.Dispose();addMenu?.Dispose();heading.Dispose();heavy.Dispose();body.Dispose();}
            base.Dispose(disposing);
        }
    }
}
