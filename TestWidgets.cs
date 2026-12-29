#if TEST
using System.Drawing.Imaging;
internal sealed partial class Studio
{
    // Without a speaker Windows refuses to play anything, so there is nothing to check.
    static bool HasSpeaker=>!string.IsNullOrEmpty(Windows.Media.Devices.MediaDevice.GetDefaultAudioRenderId(Windows.Media.Devices.AudioDeviceRole.Default));
    static void Need(bool pass,string what){if(!pass)throw new InvalidOperationException(what);}
    async Task TestSession(){
        if(!HasSpeaker){Log("SESSION SKIPPED no audio device");return;}
        if(songs.HasSession){Log("SESSION skip existing player");return;}
        using var player=new Windows.Media.Playback.MediaPlayer{IsMuted=true,AutoPlay=false};
        using var src=Windows.Media.Core.MediaSource.CreateFromStorageFile(await Windows.Storage.StorageFile.GetFileFromPathAsync(Path.Combine(Root,"Audio","Afterglow.wav")));
        const string title="Station Test 04";
        try{
            var controls=player.SystemMediaTransportControls;
            var view=controls.DisplayUpdater;
            player.Source=src;
            view.Type=Windows.Media.MediaPlaybackType.Music;
            view.MusicProperties.Title=title;view.MusicProperties.Artist="Test session";
            view.Update();
            player.Play();
            for(int i=0;i<40&&(!songs.External||songs.Title!=title);i++){
                await Task.Delay(125);
                if(i==8||i==17){view.MusicProperties.Title=title;view.Update();}
            }
            Log($"SESSION manager={songs.HasManager} linked={songs.External} own={songs.Title==title} playing={songs.Playing} enabled={songs.CanPlay}");
            Need(songs.External&&songs.Title==title&&songs.Playing,"SESSION");
            if(songs.External&&songs.Title==title&&songs.Playing&&songs.CanPlay){
                songs.Command(0);
                await Task.Delay(850);
                Log("SESSION PAUSE "+(player.PlaybackSession.PlaybackState==Windows.Media.Playback.MediaPlaybackState.Paused));
                if(songs.External&&songs.Title==title&&!songs.Playing)songs.Command(0);
                await Task.Delay(850);
                Log("SESSION PLAY "+(player.PlaybackSession.PlaybackState==Windows.Media.Playback.MediaPlaybackState.Playing));
            }
        }finally{player.Pause();player.Source=null;}
    }
    async Task TestWidgets(){
        async Task Until(Func<bool> ready,int max=65){
            for(int i=0;i<max&&!ready();i++)await Task.Delay(100);
        }
        await Until(()=>weatherTask==null,110);
        Log($"WEATHER city={opts.City} hasData={reading!=null} status={weatherStatus} manager={songs.HasManager}");
        songs.ResetDemo();
        await Task.Delay(220);
        await Shot("widgets");
        ChangeOptions(opts with{City=1});
        ChangeOptions(opts with{City=2});
        ChangeOptions(opts with{City=0});
        await Until(()=>weatherTask==null,110);
        Log($"WEATHER last={reading?.CityIndex} age-min={(DateTimeOffset.UtcNow-reading?.Observed)?.TotalMinutes:0.0}");
        ChangeOptions(opts with{Weather=false,Music=false});
        await Task.Delay(220);
        Log("HIDDEN "+await JS("[$('skyWeather').hidden,$('stationPlayer').hidden]"));
        ChangeOptions(opts with{Weather=true,Music=true});
        await Task.Delay(260);
        Log("SHOWN "+await JS("[$('skyWeather').hidden,$('stationPlayer').hidden]"));
        var rect=Screen.PrimaryScreen.Bounds;
        sign.Place(true,rect,true);forecast.Place(true,rect,true);
        await Task.Delay(240);
        async Task Touch(int x,int y){
            var pt=x*sign.Width/StationArt.SignW+((y*sign.Height/StationArt.SignH)<<16);
            PostMessageW(sign.Handle,0x200,0,pt);PostMessageW(sign.Handle,0x201,1,pt);
            await Task.Delay(40);
            PostMessageW(sign.Handle,0x202,0,pt);await Task.Delay(400);
        }
        bool sound=HasSpeaker;
        if(sound){
        await Touch(194,124);
        await Until(()=>songs.Playing||songs.Error!=null);
        await Task.Delay(500);
        Log($"PLAY demo={songs.Demo} playing={songs.Playing} position={songs.Seconds:0.00} failure={songs.TestFailure}");
        Need(songs.Playing,"PLAY");
        await Touch(194,124);
        await Until(()=>!songs.Playing);
        var pos=songs.Seconds;
        await Task.Delay(370);
        Log($"PAUSE playing={songs.Playing} drift={songs.Seconds-pos:0.000}");
        Need(!songs.Playing,"PAUSE");
        string clip=Path.Combine(Root,"Audio","Afterglow.wav");
        songs.OpenSongs([clip,clip]);
        await Until(()=>songs.Playing||songs.Error!=null);
        await Touch(246,124);
        await Until(()=>songs.Playing);
        Log($"NEXT index={songs.Index} playing={songs.Playing}");
        Need(songs.Playing&&songs.Index==1,"NEXT");
        await Touch(142,124);
        await Until(()=>songs.Playing);
        Log($"PREV index={songs.Index} playing={songs.Playing}");
        Need(songs.Playing&&songs.Index==0,"PREV");
        }else Log("PLAYBACK SKIPPED no audio device");
        songs.ResetDemo();sign.Hide();forecast.Hide();
        Log("RESET "+!songs.Playing);
        using(var a=art.Music(songs,2))a.Save(Path.Combine(Root,"sign.png"),ImageFormat.Png);
        using(var b=art.Weather(2,opts.City,reading,weatherStatus,false))b.Save(Path.Combine(Root,"forecast.png"),ImageFormat.Png);
        await JS("full(true)");
        ClientSize=new Size(1600,900);
        await Task.Delay(420);
        await Shot("widgets-full");
        Log(sound?"DONE":"DONE except playback");
    }
}
#endif
