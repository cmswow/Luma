using Windows.Media.Control;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Streams;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Sessions=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

internal sealed class StationMedia:IDisposable
{
    readonly SynchronizationContext ui=SynchronizationContext.Current!;
    readonly Action changed;
    readonly Action<string> notify;
    readonly string demo=Path.Combine(AppContext.BaseDirectory,"Audio","Afterglow.wav");
    Sessions manager;
    Session linked;
    MediaPlayer local;
    MediaSource source;
    string[] queue;
    int index,version;
    bool auto=true,disposed,busy,started;
    long nextCommand;
    public string Title{get;private set;}="Afterglow";
    public string Artist{get;private set;}="NOVA";
    public bool Playing{get;private set;}
    public bool CanPrev{get;private set;}=true;
    public bool CanNext{get;private set;}
    public bool CanPlay{get;private set;}=true;
    public Bitmap Cover{get;private set;}
    public bool External=>linked!=null;
    public bool Following=>auto;
    public bool HasSession {get{try{return manager?.GetCurrentSession()!=null;}catch{return false;}}}
    public bool HasManager=>manager!=null;
    public bool Demo=>!External&&queue.Length==1&&queue[0]==demo;
    public int Count=>queue.Length;
    public int Index=>index;
#if TEST
    public double Seconds=>local?.PlaybackSession.Position.TotalSeconds??0;
    public string TestFailure="";
#endif
    public bool Busy=>busy;
    public string Error{get;private set;}
    public StationMedia(Action changed,Action<string> notify){
        this.changed=changed;this.notify=notify;queue=[demo];
        CanPlay=File.Exists(demo);
    }
    public async void Start(){
        if(started||disposed)return;
        started=true;
        try{
            var m=await Sessions.RequestAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(7));
            if(disposed)return;
            manager=m;
            manager.CurrentSessionChanged+=OnChanged;
            manager.SessionsChanged+=OnSessions;
            Follow();
        }catch{started=false;if(!disposed)changed();}
    }
    void Dispatch(Action a){
        if(!disposed)ui.Post(_=>{if(!disposed)a();},null);
    }
    void OnChanged(Sessions s,CurrentSessionChangedEventArgs e)=>Dispatch(()=>Follow());
    void OnSessions(Sessions s,SessionsChangedEventArgs e)=>Dispatch(()=>Follow());
    void OnTrack(Session s,MediaPropertiesChangedEventArgs e)=>Dispatch(()=>{if(s==linked)ReadTrack(s);});
    void OnPlayback(Session s,PlaybackInfoChangedEventArgs e)=>Dispatch(()=>{
        if(s==linked)ReadState(s);
    });
    Session watched;
    void OnStandby(Session s,PlaybackInfoChangedEventArgs e)=>Dispatch(()=>{if(s==watched)Follow();});
    void Watch(Session session){
        if(watched==session)return;
        try{if(watched!=null)watched.PlaybackInfoChanged-=OnStandby;}catch{}
        watched=session;
        try{if(session!=null)session.PlaybackInfoChanged+=OnStandby;}catch{}
    }
    void Unlink(){
        ++version;
        try{if(linked!=null){linked.MediaPropertiesChanged-=OnTrack;linked.PlaybackInfoChanged-=OnPlayback;}}catch{}
        linked=null;
        ReplaceCover(null);
    }
    public void Follow(bool manual=false){
        if(disposed||(!manual&&!auto))return;
        if(manual){auto=true;if(manager==null)Start();}
        try{
            var s=manager?.GetCurrentSession();
            if(s==null){
                Watch(null);
                if(linked!=null)ResetDemo(true);
                if(manual)notify("Windows에서 음악을 재생하면 자동으로 연결돼요.");
                changed();return;
            }
            if(linked==s){ReadState(s);return;}
            if(!manual&&s.GetPlaybackInfo()?.PlaybackStatus!=Status.Playing){
                Watch(s);
                if(linked!=null&&!manager.GetSessions().Any(x=>x==linked))ResetDemo(true);
                return;
            }
            Watch(null);Unlink();StopLocal();
            linked=s;Title="현재 미디어";Artist="Windows";
            s.PlaybackInfoChanged+=OnPlayback;s.MediaPropertiesChanged+=OnTrack;
            ReadState(s);ReadTrack(s);
        }catch{
            if(linked!=null)ResetDemo(true);
            if(manual)notify("선택한 미디어 앱에 연결할 수 없어요.");
        }
    }
    void ReadState(Session s){
        if(s!=linked||disposed)return;
        try{
            var info=s.GetPlaybackInfo();
            if(info==null||info.PlaybackStatus==Status.Closed){ResetDemo(true);return;}
            Playing=info.PlaybackStatus==Status.Playing;
            var c=info.Controls;
            CanPlay=c.IsPlayPauseToggleEnabled||(Playing?c.IsPauseEnabled:c.IsPlayEnabled);
            CanPrev=c.IsPreviousEnabled;CanNext=c.IsNextEnabled;
            changed();
        }catch{ResetDemo(true);}
    }
    static string Clean(string s,string fallback){
        string t=s?.Replace('\r',' ').Replace('\n',' ').Trim();
        return string.IsNullOrEmpty(t)?fallback:t[..Math.Min(160,t.Length)];
    }
    static async Task<Bitmap> DecodeCover(IRandomAccessStream stream){
        if(stream.Size==0||stream.Size>6*1024*1024)return null;
        var decoder=await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
        if(decoder.PixelWidth>8192||decoder.PixelHeight>8192||decoder.PixelWidth==0||decoder.PixelHeight==0)return null;
        int size=168;
        var transform=new Windows.Graphics.Imaging.BitmapTransform{ScaledWidth=(uint)size,ScaledHeight=(uint)size};
        var pixels=await decoder.GetPixelDataAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
            Windows.Graphics.Imaging.BitmapAlphaMode.Ignore,transform,Windows.Graphics.Imaging.ExifOrientationMode.RespectExifOrientation,
            Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);
        var bytes=pixels.DetachPixelData();
        if(bytes.Length!=size*size*4)return null;
        var b=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        var data=b.LockBits(new Rectangle(0,0,size,size),System.Drawing.Imaging.ImageLockMode.WriteOnly,b.PixelFormat);
        try{System.Runtime.InteropServices.Marshal.Copy(bytes,0,data.Scan0,bytes.Length);}
        finally{b.UnlockBits(data);}
        return b;
    }
    void ReplaceCover(Bitmap b){Cover?.Dispose();Cover=b;}
    async void ReadTrack(Session s){
        var v=++version;
        try{
            var meta=await s.TryGetMediaPropertiesAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            if(v!=version||disposed||s!=linked||meta==null)return;
            Title=Clean(meta.Title,"현재 미디어");Artist=Clean(meta.Artist,Clean(meta.AlbumArtist,"Windows"));
            ReplaceCover(null);changed();
            if(meta.Thumbnail==null)return;
            using var stream=await meta.Thumbnail.OpenReadAsync();
            var b=await DecodeCover(stream);
            if(v!=version||disposed||s!=linked){b?.Dispose();return;}
            ReplaceCover(b);changed();
        }catch{ /* Art is optional. Media controls remain available. */ }
    }
    void StopLocal(){
        if(local!=null){
            try{local.MediaEnded-=Ended;local.MediaFailed-=Failed;local.PlaybackSession.PlaybackStateChanged-=LocalChanged;local.Pause();local.Source=null;}catch{}
            local.Dispose();local=null;
        }
        source?.Dispose();source=null;
    }
    void LocalChanged(MediaPlaybackSession session,object args)=>Dispatch(()=>{
        if(local==null||local.PlaybackSession!=session||External)return;
        bool state=session.PlaybackState==MediaPlaybackState.Playing;
        if(state!=Playing){Playing=state;changed();}
    });
    void Ended(MediaPlayer p,object args)=>Dispatch(()=>{
        if(p!=local||External)return;
        Playing=false;
        if(index+1<queue.Length){index++;StartLocal();}
        else{StopLocal();changed();}
    });
    void Failed(MediaPlayer p,MediaPlayerFailedEventArgs args)=>Dispatch(()=>{
        if(p!=local||External)return;
#if TEST
        TestFailure=args.Error.ToString();
#endif
        // MF_E_NO_AUDIO_PLAYBACK_DEVICE: the file is fine, but nothing can play it.
        bool silent=args.ExtendedErrorCode?.HResult==unchecked((int)0xC00D36FA);
        StopLocal();Playing=false;Error=silent?"오디오 장치 없음":"미디어 재생 실패";
        notify(silent?"소리를 낼 장치를 찾지 못했어요. 스피커나 이어폰 연결을 확인해 주세요.":
            "이 파일을 재생할 수 없어요. 다른 오디오 파일을 선택해 주세요.");changed();
    });
    void LocalLabels(){
        Title=Demo?"Afterglow":Path.GetFileNameWithoutExtension(queue[index]);
        Artist=Demo?"NOVA":queue.Length>1?$"내 음악   {index+1} / {queue.Length}":"내 음악";
        CanPlay=File.Exists(queue[index]);CanPrev=true;CanNext=queue.Length>1;
        Playing=false;Error=null;
    }
    public void ResetDemo(bool follow=false){
        if(disposed)return;
        auto=follow;if(!follow)Watch(null);
        Unlink();StopLocal();queue=[demo];index=0;LocalLabels();changed();
    }
    public void OpenSongs(string[] files){
        if(disposed||files.Length==0)return;
        auto=false;Watch(null);Unlink();StopLocal();
        queue=files.Take(500).ToArray();index=0;StartLocal();
    }
    async void StartLocal(){
        if(disposed)return;
        int v=++version;
        StopLocal();ReplaceCover(null);LocalLabels();changed();
        try{
            var file=await StorageFile.GetFileFromPathAsync(queue[index]);
            if(v!=version||disposed||External)return;
            local=new MediaPlayer{AutoPlay=false,Volume=.65};
#if TEST
            local.IsMuted=true;
#endif
            local.CommandManager.IsEnabled=false;
            local.MediaEnded+=Ended;local.MediaFailed+=Failed;
            local.PlaybackSession.PlaybackStateChanged+=LocalChanged;
            source=MediaSource.CreateFromStorageFile(file);
            local.Source=source;local.Play();
            if(Demo)return;
            try{
                var tag=await file.Properties.GetMusicPropertiesAsync();
                if(v!=version||disposed)return;
                Title=Clean(tag.Title,Title);Artist=Clean(tag.Artist,Artist);changed();
                using var stream=await file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.MusicView,168);
                if(stream==null||stream.Type!=Windows.Storage.FileProperties.ThumbnailType.Image)return;
                var b=await DecodeCover(stream);
                if(v!=version||disposed){b?.Dispose();return;}
                ReplaceCover(b);changed();
            }catch{}
        }catch(Exception err){
            if(v!=version||disposed)return;
#if TEST
            TestFailure=err.GetType().Name+" "+err.Message;
#else
            _=err;
#endif
            StopLocal();Playing=false;Error="파일을 확인해 주세요";
            notify("오디오 파일을 열 수 없어요. 표지판에서 다른 음악을 선택해 주세요.");changed();
        }
    }
    public async void Command(int delta){
        if(disposed||busy||Environment.TickCount64<nextCommand)return;
        if(delta==0?!CanPlay:delta<0?!CanPrev:!CanNext)return;
        nextCommand=Environment.TickCount64+240;
        busy=true;
        try{
            if(linked is Session s){
                var op=delta<0?s.TrySkipPreviousAsync():delta>0?s.TrySkipNextAsync():
                    s.GetPlaybackInfo().Controls.IsPlayPauseToggleEnabled?s.TryTogglePlayPauseAsync():
                    Playing?s.TryPauseAsync():s.TryPlayAsync();
                bool ok=await op.AsTask().WaitAsync(TimeSpan.FromSeconds(4));
                if(disposed||s!=linked)return;
                if(!ok)notify("연결한 앱이 이 동작을 지원하지 않아요.");
                ReadState(s);
            }else if(delta!=0){
                index=(index+queue.Length+delta)%queue.Length;
                if(local==null&&queue.Length==1){LocalLabels();changed();}
                else StartLocal();
            }else if(local==null)StartLocal();
            else if(Playing)local.Pause();
            else local.Play();
        }catch{if(!disposed)notify("지금은 재생 명령을 처리할 수 없어요.");}
        finally{busy=false;}
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        try{if(manager!=null){manager.CurrentSessionChanged-=OnChanged;manager.SessionsChanged-=OnSessions;}}catch{}
        Watch(null);Unlink();StopLocal();manager=null;
    }
}
