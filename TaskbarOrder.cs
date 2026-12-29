internal sealed partial class DesktopDock
{
    // Keep handles and PIDs only while their group exists. Stored keys are ranks,
    // never launch targets, and do not create pins or resurrect closed apps.
    List<string> sessionOrder=[];
    string[] loadedOrder;
    static bool StableKey(string key){
        if(key==null||key.Length is <5 or >1028)return false;
        return key[..4] switch{
            "pin:"=>key.Length==5&&char.IsAsciiDigit(key[4]),
            "exe:"=>IsLocalExe(key[4..])&&!key.Any(char.IsControl),
            "app:"=>IsPackage(key[4..]),
            "lnk:"=>IsShell(key[4..]),
            _=>false
        };
    }
    static string[] CleanOrder(IEnumerable<string> keys)=>
        (keys??[]).Where(StableKey).Distinct(StringComparer.OrdinalIgnoreCase).Take(256).ToArray();

    // Substitute only the requested keys. Other positions (including closed
    // groups) remain intact when pins are edited or visible tasks are dragged.
    static List<string> ReplaceSlots(IEnumerable<string> order,string[] keys){
        var selected=keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result=new List<string>();
        int next=0;
        foreach(string id in order)
            result.Add(selected.Contains(id)?keys[next++]:id);
        while(next<keys.Length)result.Add(keys[next++]);
        return result;
    }
    static App[] OrderedPins(IEnumerable<string> order,IEnumerable<App> pins){
        var rank=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach(string id in order??[])rank.TryAdd(id,rank.Count);
        // Stable sort appends newly discovered tasks in their existing order.
        return pins.OrderBy(a=>rank.GetValueOrDefault(a.Key,int.MaxValue)).ToArray();
    }
    static string[] ReorderPins(string[] order,App[] pins){
        if(order==null||order.Length==0)return [];
        return CleanOrder(ReplaceSlots(CleanOrder(order),pins.Select(a=>a.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()));
    }
    internal static bool MoveTaskbarItem(List<string> order,IReadOnlyList<string> shown,int source,int target){
        if((uint)source>=shown.Count||(uint)target>=shown.Count||source==target)return false;
        var active=shown.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(active.Count!=shown.Count)return false;
        var moved=shown.ToList();
        moved.RemoveAt(source);
        moved.Insert(target,shown[source]);
        int inactive=0;
        var retained=order.Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(k=>active.Contains(k)||(StableKey(k)&&++inactive<=128));
        var next=ReplaceSlots(retained,moved.ToArray());
        order.Clear();
        order.AddRange(next);
        return true;
    }
    void OrderTasks(){
        if(!ReferenceEquals(loadedOrder,prefs.Order)){
            loadedOrder=prefs.Order;
            sessionOrder=CleanOrder(loadedOrder).ToList();
        }
        if(sessionOrder.Count==0)return;
        sessionOrder.RemoveAll(id=>!counts.ContainsKey(id)&&!StableKey(id));
        var sorted=OrderedPins(sessionOrder,dockItems);
        dockItems.Clear();
        dockItems.AddRange(sorted);
    }
    void MoveTask(int source,int target){
        if(designer!=null||source==target||source<0||target<0||source>=dockItems.Count||target>=dockItems.Count)return;
        Scan();
        // The visible layout can be up to one scan old at button release.
        bool Present(App item)=>Pinned(item)||Count(item)>0;
        if(!Present(dockItems[source])||!Present(dockItems[target])){nextScan=0;return;}
        var shown=dockItems.Select(a=>a.Key).ToArray();
        var order=sessionOrder.ToList();
        if(!MoveTaskbarItem(order,shown,source,target))return;
        var stored=CleanOrder(order);
        var pins=OrderedPins(order,prefs.Pins);
        // Commit synchronously refreshes the bar. Preserve transient ranks in
        // this session even though they aren't written to the preferences file.
        var previous=sessionOrder;
        sessionOrder=order;
        loadedOrder=stored;
        if(!Commit(prefs with{Order=stored,Pins=pins})){
            sessionOrder=previous;
            loadedOrder=prefs.Order;
        }
    }
}
