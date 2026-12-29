using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text.Json;

internal sealed partial class Studio
{
    sealed record WidgetOptions(bool Music=true,bool Weather=true,int City=0);
    WidgetOptions opts=new();
    StationArt art;
    StationMedia songs;
    StationOverlay sign,forecast;
    ContextMenuStrip widgetMenu;
    ToolStripMenuItem showSign,showWeather;
    readonly System.Windows.Forms.Timer waveTime=new(){Interval=180};
    CancellationTokenSource weatherTask;
    StationWeather.Reading reading;
    DateTimeOffset refreshAt;
    string weatherStatus="";
    bool widgetsReady,artPreviewPending;
    bool PreviewingStation=>!sessionLocked&&Visible&&WindowState!=FormWindowState.Minimized&&
        HasStation(current)&&editor?.CoreWebView2!=null;
    readonly record struct MusicState(string Title,string Artist,string Error,Bitmap Cover,
        bool Playing,bool Prev,bool Play,bool Next,bool External,int Count,int Theme,int Accent,bool Board);
    MusicState MusicSnapshot(Scene scene)=>new(songs.Title,songs.Artist,songs.Error,songs.Cover,
        songs.Playing,songs.CanPrev,songs.CanPlay,songs.CanNext,songs.External,songs.Count,art.Theme,art.Accent,HasBoards(scene));
    MusicState? lastMusic,previewMusic;
    (int City,StationWeather.Reading Value,string Status,int Theme,int Accent)? previewWeather;
    string signImage,cityImage;
    string OptionsPath=>Path.Combine(data,"station-widgets.json");
    void InitWidgets(){
        if(widgetsReady)return;
        widgetsReady=true;
        try{
            if(File.Exists(OptionsPath))opts=JsonSerializer.Deserialize<WidgetOptions>(File.ReadAllText(OptionsPath))??new();
        }catch{opts=new();}
        if((uint)opts.City>=StationWeather.Cities.Length)opts=opts with{City=0};
        art=new StationArt();
        songs=new StationMedia(ChangeMusic,WidgetNote);
        sign=new StationOverlay(true,(z,h,p)=>art.MusicPanel(songs,z,h,p,HasBoards(wallScene)),MusicButton,MusicHint){
            DrawWave=(g,panel,z)=>art.DrawWave(g,panel,z,Phase(),HasBoards(wallScene))
        };
        forecast=new StationOverlay(false,(z,h,p)=>art.Weather(z,opts.City,reading,weatherStatus,h>=0),
            (i,p)=>{if(i==5)WeatherLink();else OpenWidgetMenu(p,true);},
            i=>i==5?"Open-Meteo 날씨 데이터":WeatherInfo()+" · 지역 변경");
        waveTime.Tick+=(_,_)=>{if(!exiting&&sign.Visible)sign.RefreshWave();};
        if(opts.Music)songs.Start();
    }
    void WidgetNote(string message){
        if(exiting)return;
        if(tray!=null&&WindowState==FormWindowState.Minimized)tray.ShowBalloonTip(3500,"Luma",message,ToolTipIcon.Info);
        else Toast(message);
    }
    void WeatherLink(){
        try{Process.Start(new ProcessStartInfo("https://open-meteo.com/"){UseShellExecute=true});}
        catch{WidgetNote("Open-Meteo 페이지를 열 수 없어요.");}
    }
    string WeatherInfo(){
        string city=StationWeather.Cities[opts.City].Name;
        if(reading==null)return city+" · "+weatherStatus;
        return city+"  "+reading.Celsius.ToString("0.0")+"°C · "+StationWeather.Description(reading.Code)+" · "+
            reading.Observed.ToOffset(TimeSpan.FromHours(9)).ToString("HH:mm")+" KST";
    }
    void ResetWeather(){
        weatherTask?.Cancel();weatherTask=null;
        reading=null;weatherStatus="";refreshAt=default;
    }
    async void RefreshWeather(){
        if(!opts.Weather||weatherTask!=null||exiting)return;
        var city=opts.City;
        var request=weatherTask=new CancellationTokenSource();
        if(reading==null)weatherStatus="조회 중";
        ChangeWeather();
        try{
            var result=await StationWeather.LoadAsync(city,request.Token);
            if(request!=weatherTask||request.IsCancellationRequested||exiting||city!=opts.City)return;
            var age=DateTimeOffset.UtcNow-result.Observed;
            if(age.TotalHours>2||age.TotalMinutes< -45)throw new InvalidDataException();
            reading=result;
            weatherStatus=age.TotalMinutes>45?"이전 정보":"";
            refreshAt=DateTimeOffset.UtcNow.AddMinutes(15);
        }catch(Exception){
            if(request!=weatherTask||exiting||request.IsCancellationRequested)return;
            if(reading!=null&&(DateTimeOffset.UtcNow-reading.Observed).TotalHours>2)reading=null;
            weatherStatus=reading==null?"연결 확인":"이전 정보";
            refreshAt=DateTimeOffset.UtcNow.AddMinutes(3);
        }finally{
            request.Dispose();
            if(request==weatherTask){weatherTask=null;ChangeWeather();}
        }
    }
    void ChangeWeather(){
        if(exiting)return;
        forecast?.RefreshArt();PushWidgets();
    }
    void ChangeMusic(){
        if(exiting)return;
        var state=MusicSnapshot(wallScene);
        if(lastMusic==state)return;
        lastMusic=state;
        sign?.RefreshArt();AnimateSign();PushWidgets();
    }
    float Phase()=>songs.Playing&&SystemInformation.UIEffectsEnabled&&!frozen&&!displayOff?1+(Environment.TickCount64%50000)*.006f:0;
    void AnimateSign(){
        bool playing=sign.Visible&&songs.Playing&&!frozen&&!displayOff&&SystemInformation.UIEffectsEnabled;
        if(waveTime.Enabled!=playing){
            waveTime.Enabled=playing;
            if(!playing&&sign.Visible&&songs.Playing)sign.RefreshWave();
        }
    }
    void SyncWidgets(){
        if(!widgetsReady||exiting)return;
        var scene=wallScene;
        bool active=screen!=null&&host!=null&&!covered&&!sessionLocked&&HasStation(scene);
        bool clock=scene?.project is JsonElement conf&&conf.TryGetProperty("clock",out var c)&&c.ValueKind==JsonValueKind.True;
        var r=Screen.PrimaryScreen.Bounds;
        sign.Place(active&&opts.Music,r,clock,HasBoards(scene));
        forecast.Place(active&&opts.Weather,r,clock,HasBoards(scene));
        if(WidgetHitRegion.Missing(sign))sign.Present();
        if(WidgetHitRegion.Missing(forecast))forecast.Present();
        AnimateSign();
        if(opts.Weather&&(active||PreviewingStation)&&DateTimeOffset.UtcNow>=refreshAt)RefreshWeather();
    }
    void ChangeOptions(WidgetOptions options){
        if(exiting)return;
        if(opts.City!=options.City||opts.Weather!=options.Weather)ResetWeather();
        bool begin=options.Music&&!opts.Music;
        opts=options;
        string stage=OptionsPath+".tmp";
        try{File.WriteAllText(stage,JsonSerializer.Serialize(opts));File.Move(stage,OptionsPath,true);}
        catch{TryDelete(stage);WidgetNote("이번 실행에만 위젯 설정을 적용했어요.");}
        if(showSign!=null)showSign.Checked=opts.Music;
        if(showWeather!=null)showWeather.Checked=opts.Weather;
        if(begin)songs.Start();
        SyncWidgets();forecast.RefreshArt();sign.RefreshArt();PushWidgets();
    }
    static string PreviewImage(Bitmap b){
        using(b)using(var s=new MemoryStream()){
            b.Save(s,ImageFormat.Png);
            return "data:image/png;base64,"+Convert.ToBase64String(s.GetBuffer(),0,(int)s.Length);
        }
    }
    void PushWidgets(){
        if(exiting||!widgetsReady||artPreviewPending||!PreviewingStation)return;
        artPreviewPending=true;
        BeginInvoke((Action)(()=>{
            try{
                if(exiting||!PreviewingStation)return;
                if(opts.Weather&&DateTimeOffset.UtcNow>=refreshAt)RefreshWeather();
            }finally{artPreviewPending=false;}
            var music=MusicSnapshot(current);
            if(opts.Music&&previewMusic!=music){
                signImage=PreviewImage(art.Music(songs,2,board:HasBoards(current)));
                previewMusic=music;
            }
            var weather=(opts.City,reading,weatherStatus,art.Theme,art.Accent);
            if(opts.Weather&&previewWeather!=weather){
                cityImage=PreviewImage(art.Weather(2,opts.City,reading,weatherStatus,false));
                previewWeather=weather;
            }
            Post(new{type="widgets",music=opts.Music,weather=opts.Weather,
                sign=opts.Music?signImage:"",
                city=opts.Weather?cityImage:"",
                playing=songs.Playing,canNext=songs.CanNext,canPlay=songs.CanPlay,canPrev=songs.CanPrev,info=WeatherInfo(),track=songs.Title+" · "+songs.Artist});
        }));
    }
    void AddWidgetTray(ContextMenuStrip menu){
        showSign=new ToolStripMenuItem("음악 표지판 표시"){Checked=opts.Music};
        showWeather=new ToolStripMenuItem("날씨 표시"){Checked=opts.Weather};
        showSign.Click+=(_,_)=>ChangeOptions(opts with{Music=!opts.Music});
        showWeather.Click+=(_,_)=>ChangeOptions(opts with{Weather=!opts.Weather});
        menu.Items.Add(showSign);menu.Items.Add(showWeather);
        var player=new ToolStripMenuItem("음악 제어");
        player.DropDownOpening+=(_,_)=>{player.DropDownItems.Clear();AddMusicItems(player.DropDownItems);};
        menu.Items.Add(player);
        var cities=new ToolStripMenuItem("날씨 지역");
        cities.DropDownOpening+=(_,_)=>{cities.DropDownItems.Clear();AddCities(cities.DropDownItems);};
        menu.Items.Add(cities);
    }
    void AddCities(ToolStripItemCollection items){
        for(int i=0;i<StationWeather.Cities.Length;i++){
            int k=i;
            var choice=new ToolStripMenuItem(StationWeather.Cities[k].Name){Checked=k==opts.City};
            choice.Click+=(_,_)=>ChangeOptions(opts with{City=k,Weather=true});
            items.Add(choice);
        }
    }
    void AddMusicItems(ToolStripItemCollection items){
        items.Add(songs.Playing?"일시정지":"재생",null,(_,_)=>songs.Command(0)).Enabled=songs.CanPlay;
        items.Add("이전 곡",null,(_,_)=>songs.Command(-1)).Enabled=songs.CanPrev;
        items.Add("다음 곡",null,(_,_)=>songs.Command(1)).Enabled=songs.CanNext;
        items.Add(new ToolStripSeparator());
        items.Add("오디오 파일 열기…",null,(_,_)=>ChooseSongs());
        items.Add(new ToolStripMenuItem("Windows 미디어 자동 연결",null,(_,_)=>songs.Follow(true)){Checked=songs.Following});
        items.Add(new ToolStripMenuItem("기본 연주곡 · Afterglow",null,(_,_)=>songs.ResetDemo()){Checked=songs.Demo&&!songs.Following});
    }
    void OpenWidgetMenu(Point pt,bool weatherOnly=false,bool musicOnly=false){
        if(widgetMenu?.Visible==true)return;
        widgetMenu?.Dispose();
        var menu=widgetMenu=new ContextMenuStrip{AccessibleName="위젯 설정",ShowCheckMargin=true,ShowImageMargin=false};
        if(!weatherOnly){
            var show=new ToolStripMenuItem("음악 표지판 표시",null,(_,_)=>ChangeOptions(opts with{Music=!opts.Music})){Checked=opts.Music};
            menu.Items.Add(show);AddMusicItems(menu.Items);
        }
        if(!musicOnly){
            if(!weatherOnly)menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("날씨 표시",null,(_,_)=>ChangeOptions(opts with{Weather=!opts.Weather})){Checked=opts.Weather});
            var region=new ToolStripMenuItem("지역 변경 · "+StationWeather.Cities[opts.City].Name);
            AddCities(region.DropDownItems);menu.Items.Add(region);
            menu.Items.Add("기기 위치를 사용하지 않아요").Enabled=false;
            menu.Items.Add("날씨 새로고침",null,(_,_)=>RefreshWeather()).Enabled=opts.Weather&&weatherTask==null;
            menu.Items.Add("날씨 제공 · Open-Meteo ↗",null,(_,_)=>WeatherLink());
        }
        menu.Show(pt);
    }
    void ChooseSongs(){
        using var dialog=new OpenFileDialog{Title="음악 열기 · 여러 파일을 선택하면 순서대로 재생해요",Filter="오디오 파일|*.mp3;*.m4a;*.aac;*.wav;*.flac;*.wma;*.ogg;*.opus",Multiselect=true,RestoreDirectory=true,CheckFileExists=true};
        if(dialog.ShowDialog()!=DialogResult.OK)return;
        if(!opts.Music)ChangeOptions(opts with{Music=true});
        songs.OpenSongs(dialog.FileNames);
    }
    string MusicHint(int k)=>k switch{
        0=>songs.Count==1&&!songs.External?"처음부터":"이전 곡",
        1=>songs.Playing?"일시정지":"재생",
        2=>songs.CanNext?"다음 곡":songs.External?"다음 곡을 지원하지 않아요":"앨범 표지에서 여러 곡을 열 수 있어요",
        3=>"내 음악 열기 · 여러 곡 선택 가능",
        _=>songs.Title+" · "+songs.Artist+"  /  재생 소스 선택"
    };
    void MusicButton(int k,Point pt){
        if(k==4)OpenWidgetMenu(pt,false,true);
        else if(k==3)ChooseSongs();
        else if(k>=0&&k<3)songs.Command(k-1);
    }
    void WidgetAction(JsonElement x){
        int k=x.GetProperty("button").GetInt32();
        if(k==6)OpenWidgetMenu(Cursor.Position);
        else if(k==5)WeatherLink();
        else if(k==4)OpenWidgetMenu(Cursor.Position,true);
        else if(k==7)OpenWidgetMenu(Cursor.Position,false,true);
        else if(k>=0&&k<=3)MusicButton(k,Cursor.Position);
    }
    void DisposeWidgets(){
        weatherTask?.Cancel();waveTime.Dispose();widgetMenu?.Dispose();
        songs?.Dispose();sign?.Dispose();forecast?.Dispose();art?.Dispose();
    }
}
