using System.Text.Json;

// When the wallpaper owns playback, keep the editor state rather than a
// second Chromium renderer. Unfinished brush strokes and loads stay live.
internal sealed partial class Studio
{
    Scene parked;
    JsonElement resume;
    bool waking;
    void ParkPreview(JsonElement state)
    {
        if(editor==null||current==null||pending!=null||applying||task!=null||screen==null)return;
        long rev=state.GetProperty("id").GetInt64();
        var view=editor;
        BeginInvoke((Action)(()=>{
            if(exiting||WindowState!=FormWindowState.Minimized||view!=editor||
               revision!=rev||pending!=null||task!=null||screen==null||applying||waking)return;
            parked=current with{project=state.GetProperty("config")};
            resume=state.GetProperty("resume");
            signImage=cityImage=null;previewWeather=null;previewMusic=null;
            editor=null;
            Controls.Remove(view);
            view.Dispose();
        }));
    }
    async void WakeEditor()
    {
        if(exiting||waking||editor!=null||parked==null)return;
        waking=true;
        var view=editor=CreateView();
        try{
            Controls.Add(view);
            lastHidden=null;
            await Initialize(view,false);
        }catch(Exception){
            if(exiting)return;
            Controls.Remove(view);editor=null;view.Dispose();
            if(tray!=null)tray.ShowBalloonTip(3600,"Luma","편집기를 다시 열 수 없어요. 트레이에서 편집기 열기를 다시 선택해 주세요.",ToolTipIcon.Warning);
        }finally{waking=false;}
    }
    bool ReopenPreview()
    {
        if(parked==null)return false;
        pending=parked;
        parked=null;
        Post(new{type="start",id=++revision});
        Post(new{type="scene",scene=pending,id=revision,resume});
        Post(new{type="applied",active=screen!=null});
        resume=default;
        lastHidden=null;
        return true;
    }
}
