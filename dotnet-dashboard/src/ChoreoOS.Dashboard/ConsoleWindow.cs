using Avalonia;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ChoreoOS.Workflows;
using Temporalio.Client;
using System.Diagnostics;
using System.Text.Json;

namespace ChoreoOS.Dashboard;

public sealed class ConsoleWindow : Window
{
    static readonly IBrush Base = Brush.Parse("#0C131B"), Panel = Brush.Parse("#141F2B"),
        Muted = Brush.Parse("#9AADB9"), Mint = Brush.Parse("#6FECC4"), Ink = Brush.Parse("#EFF7FA"),
        Violet = Brush.Parse("#C4A9FF"), Rule = Brush.Parse("#26394B");
    static readonly string[] Pages = ["Overview","Studio","Timeline","Performance","Recovery lab","Workflows"];
    static readonly string[] Actions = ["CREATE_CHOREOGRAPHY","ADD_DANCER","MOVE_DANCER","REMOVE_DANCER","DEFINE_FORMATION"];
    readonly Station vm;
    readonly CancellationTokenSource lifetime = new();
    readonly TextBlock health = Txt("Connecting", 13, Mint), heading = Txt("",31,Ink,true),
        warning = Txt("",13,Violet), feedback = Txt("",14,Mint), subtitle=Txt("",14,Muted);
    readonly TextBox show = Field("Choreography ID","opening"), dancer=Field("Dancer or formation ID"),
        x=Field("X mm","1000"), y=Field("Y mm","1000"), members=Field("Dancer IDs, comma separated");
    readonly ComboBox action=new(){ ItemsSource=Actions, SelectedIndex=0, HorizontalAlignment=HorizontalAlignment.Stretch };
    readonly StagePlot plot=new(){ Height=378 };
    readonly TextBlock stageTitle=Txt("",16,Ink,true), stageDetail=Txt("",13,Muted);
    readonly ContentControl live=new(), detail=new();
    readonly StackPanel menu=Stack();
    readonly Button reviewed=ButtonFor("I reviewed the expired operation");
    readonly Button send=ButtonFor("Submit command");
    readonly List<string> lab = [];
    int page;
    bool busy, labBusy;
    readonly ScrollViewer viewport=new();
    readonly HashSet<string> labEvents=[];
    readonly HashSet<int> recoveredIds=[];
    string election="—", resumed="—", finalIndex="—";
    string? labResult,verificationId;
    readonly TextBlock coords=Txt("Position in millimetres",12,Muted);
    void SetCoordinates(int a,int b)
    {
        x.Text=a.ToString();
        y.Text=b.ToString();
    }
    void UpdateTarget()
    {
        plot.SetTarget(plot.Selected!=null && int.TryParse(x.Text,out var a) &&
            int.TryParse(y.Text,out var b) ? (a,b) : null);
    }
    void UpdateFields()
    {
        x.IsVisible=y.IsVisible=coords.IsVisible=action.SelectedIndex is 1 or 2;
        dancer.IsVisible=action.SelectedIndex>0;
        members.IsVisible=action.SelectedIndex==4;
        plot.Selected=page==1 && coords.IsVisible ? SetCoordinates : null;
        UpdateTarget();
    }
    readonly bool autoPoll;
    readonly TextBlock workflowText=Txt("Select Refresh to connect to Temporal.",14,Muted);
    readonly TextBox workflowId=Field("Workflow ID");
    readonly StackPanel runs=Stack();
    readonly Button release=ButtonFor("Release performance");
    readonly Button cancel=ButtonFor("Cancel selected");
    readonly Button refresh=ButtonFor("Refresh");
    readonly Button verify=ButtonFor("Verify recovery");
    string? selectedRun,selectedId;
    bool running,waiting;
    ITemporalClient? temporal;
    bool loadingWorkflows;
    DateTime refreshed;
    static StackPanel Stack(params Control[] items)
    {
        var p=new StackPanel { Spacing=12 };
        foreach (var item in items) p.Children.Add(item);
        return p;
    }
    static TextBlock Txt(string text,double size=14,IBrush? brush=null,bool bold=false) => new()
    {
        Text=text,FontSize=size,Foreground=brush??Ink,FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,
        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center
    };
    static TextBox Field(string label,string value="") => new(){ Watermark=label,Text=value,MinWidth=75 };
    static Border Card(Control c) => new(){ Background=Panel,BorderBrush=Rule,BorderThickness=new Thickness(1),
        Padding=new Thickness(18),CornerRadius=new CornerRadius(12),Child=c };
    static Button ButtonFor(string name) => new(){Content=name,Padding=new Thickness(15,10),
        CornerRadius=new CornerRadius(7), Background=Rule, Foreground=Ink,FontWeight=FontWeight.Medium};
    static Grid Row(string columns,params Control[] items)
    {
        var g=new Grid {ColumnDefinitions=new ColumnDefinitions(columns),ColumnSpacing=12};
        for(int i=0;i<items.Length;i++){ Grid.SetColumn(items[i],i); g.Children.Add(items[i]); }
        return g;
    }
    static Button ActionButton(string name,Action fn)
    {
        var b=ButtonFor(name); b.Click+=(_,_)=>fn(); return b;
    }
    void HandleShortcut(object? sender, KeyEventArgs e)
    {
        var modifier=OperatingSystem.IsMacOS()?KeyModifiers.Meta:KeyModifiers.Control;
        if (e.KeyModifiers!=modifier) return;
        var route=Array.IndexOf(new[]{Key.D1,Key.D2,Key.D3,Key.D4,Key.D5,Key.D6},e.Key);
        if(route>=0) Navigate(route);
        else if(page==4 && e.Key==Key.R && LabEnabled && !labBusy) _=RunLab();
        else if(page==5 && e.Key==Key.R && !loadingWorkflows) _=Flows("verify");
        else if(page==1 && e.Key==Key.Enter && send.IsEnabled) _=Submit();
        else if(page==1 && e.Key==Key.D && dancer.IsVisible)
        {
            dancer.Focus();
            dancer.SelectAll();
        }
        else return;
        e.Handled=true;
    }

    public ConsoleWindow(Station station) : this(station,true) {}
    public ConsoleWindow(Station station,bool poll)
    {
        vm=station;
        autoPoll=poll;
        Title="ChoreoLog   /   Systems in Motion";
        Width=1250; Height=855; MinWidth=875; MinHeight=630;
        Background=Base;
        var rail=Stack(Txt("◉   ChoreoLog",23,Mint,true),Txt("SYSTEMS IN MOTION",11,Muted),menu,
            Txt(OperatingSystem.IsMacOS()?"⌘ + 1–6   Change view":"Ctrl + 1–6   Change view",12,Muted));
        menu.Margin=new Thickness(0,35,0,0);
        for(int i=0;i<Pages.Length;i++)
        {
            int target=i;
            var b=ActionButton($"{i+1:00}     {Pages[i]}",()=>Navigate(target));
            b.HorizontalAlignment=HorizontalAlignment.Stretch;
            b.Padding=new Thickness(13,13);
            menu.Children.Add(b);
        }
        var header=Stack(Row("*,Auto",heading,health),subtitle,warning);
        var main=Stack(header,live,detail);
        main.Spacing=18;
        main.Margin=new Thickness(22,28,30,28);
        var railFrame=new Border {Background=Brush.Parse("#101C26"),Child=rail,Padding=new Thickness(18,30)};
        viewport.Content=main;
        Content=Row("212,*",railFrame,viewport);
        x.TextChanging+=(_,_)=>UpdateTarget();
        y.TextChanging+=(_,_)=>UpdateTarget();
        action.SelectionChanged+=(_,_)=>UpdateFields();
        send.Background=Mint;send.Foreground=Base;
        reviewed.Click+=(_,_)=>{
            vm.AcknowledgeExpiry();
            feedback.Text="No command sent. The next submission will use a new operation ID.";
            Paint();
        };
        send.Click+=async (_,_)=>await Submit();
        foreach(var (control,name) in new (Control,string)[]{
            (action,"Command type"),(show,"Choreography ID"),(dancer,"Dancer or formation ID"),
            (x,"X position in millimetres"),(y,"Y position in millimetres"),
            (members,"Formation member IDs"),(workflowId,"Temporal workflow ID"),
            (health,"Gateway connections"),(feedback,"Command result")})
            AutomationProperties.SetName(control,name);
        workflowId.TextChanging+=(_,_)=>{
            selectedId=selectedRun=null;
            running=waiting=false;
            UpdateWorkflowActions();
            workflowText.Text="Refresh to inspect this ID or select a run below.";
            if(page==5) Title="ChoreoLog   /   Workflows";
        };
        UpdateWorkflowActions();
        refresh.Click+=async (_,_)=>await Flows("refresh");
        release.Click+=async (_,_)=>await Flows("release");
        cancel.Click+=async (_,_)=>await Flows("cancel");
        verify.Click+=async (_,_)=>await Flows("verify");
        AddHandler(KeyDownEvent,HandleShortcut,Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Navigate(0);
        Opened+=async (_,_)=>{ if(autoPoll) await Run(); };
        Closed+=(_,_)=>lifetime.Cancel();
    }

    async Task Run()
    {
        while(!lifetime.IsCancellationRequested)
        {
            try
            {
                await vm.Poll(lifetime.Token);
                if(page==5 && DateTime.UtcNow-refreshed>TimeSpan.FromSeconds(6) && !workflowId.IsFocused && !runs.IsKeyboardFocusWithin)
                    _=Flows("refresh");
                Paint();
            }
            catch(OperationCanceledException) when(lifetime.IsCancellationRequested){return;}
            catch(Exception e){live.Content=null; Paint(); warning.Text=e.Message;warning.IsVisible=true;health.Text="Disconnected";}
            try { await Task.Delay(1200,lifetime.Token); }
            catch(OperationCanceledException){return;}
        }
    }

    public void Navigate(int index)
    {
        viewport.Offset=default;
        page=index;
        for(int i=0;i<menu.Children.Count;i++)
        {
            var b=(Button)menu.Children[i];
            b.Background=i==page?Brush.Parse("#1B3C3F"):Brushes.Transparent;
            b.Foreground=i==page?Mint:Muted;
        }
        heading.Text=Pages[index];
        Title=$"ChoreoLog   /   {Pages[index]}   /   Systems in Motion";
        subtitle.Text=new[]{"Local node observations  /  quorum-confirmed stage","Pick a stage position or enter coordinates. " + (OperatingSystem.IsMacOS()?"⌘":"Ctrl") + "+D focuses the ID field. "+(OperatingSystem.IsMacOS()?"⌘":"Ctrl")+"+Enter submits.",
            "Recent committed events and locally observed changes of leadership","Session measurements and runtime counters",
            "Isolated test processes only. Connected nodes are never terminated.","Durable runs on the configured Temporal service"}[index];
        detail.Content=null;
        live.Content=null;
        if(index is 0 or 1)
        {
            // These controls are reused across views. Detach each visual before reparenting it.
            foreach(var c in new Control[]{plot,stageTitle,stageDetail,action,show,dancer,x,y,coords,members,send,feedback,reviewed})
                if(c.Parent is Avalonia.Controls.Panel p) p.Children.Remove(c);
            var stage=Card(Stack(stageTitle,plot,stageDetail));
            if(index==0) detail.Content=stage;
            else
            {
                var form=Card(Stack(Txt("COMMAND",12,Mint,true),action,show,dancer,
                    coords,Row("*,*",x,y),members,send,feedback,reviewed));
                detail.Content=Row("*,275",stage,form);
            }
        }
        if(index==4)
        {
            var launch=ButtonFor("Run failover and partition test");
            launch.IsEnabled=LabEnabled && !labBusy;
            launch.Click+=async (_,_)=>await RunLab();
            detail.Content=Card(Stack(Txt(LabEnabled?"Temporary cluster ready":"Lab disabled",18,Ink,true),
                Txt(LabEnabled?"Run the isolated exercise with "+Shortcut+"+R. The demo starts three temporary nodes and disrupts their peer links.":"Set CHOREO_TEST_MODE=1 and CHOREO_BIN, then launch from the repository root.",14,Muted),launch));
        }
        if(index==5) SetupFlows();
        Paint();
    }

    static Control Stat(string label,string value,IBrush? color=null) =>
        Card(Stack(Txt(label.ToUpperInvariant(),11,Muted,true),Txt(value,23,color??Ink,true)));

    (ulong Index,string Raw)[] renderedEvents=[];
    string? renderedLeadership;
    void PaintTimeline(Frame state)
    {
        var leadership=string.Join("\n",vm.Transitions.Take(6));
        var records=state.Events.Reverse().Select(e=>(e.Index,Raw:e.CanonicalEvent)).ToArray();
        // Leave focused controls, text selection and open details alone when polling.
        if(live.Content!=null && leadership==renderedLeadership && records.SequenceEqual(renderedEvents))
            return;
        renderedEvents=records;
        renderedLeadership=leadership;
        var events=Stack(Txt("COMMITTED   /   LATEST FIRST",12,Mint,true));
        foreach(var (index,raw) in records)
        {
            var (title,context)=Timeline.Describe(raw);
            var text=new SelectableTextBlock {Text=raw,Foreground=Muted,FontSize=13,
                TextWrapping=TextWrapping.Wrap,IsVisible=false};
            var toggle=ButtonFor("Details");
            AutomationProperties.SetName(toggle,$"Show event {index} details");
            toggle.Click+=(_,_)=>{
                text.IsVisible=!text.IsVisible;
                toggle.Content=text.IsVisible?"Hide":"Details";
                AutomationProperties.SetName(toggle,$"{(text.IsVisible?"Hide":"Show")} event {index} details");
            };
            var summary=Stack(Txt(title,14,Ink,true),Txt(context,12,Muted));
            summary.Spacing=3;
            events.Children.Add(Row("48,*,Auto",Txt($"#{index}",14,Mint,true),summary,toggle));
            events.Children.Add(text);
        }
        if(records.Length==0) events.Children.Add(Txt("No retained events available.",14,Muted));
        live.Content=Stack(Card(Stack(Txt("Observed leadership",16,Ink,true),
            Txt(leadership,14,Muted))),Card(events));
    }

    public void Paint()
    {
        var state=vm.Current;
        var n=state?.Leader;
        health.Text=state==null?"Connecting":$"{state.Peers.Count(p=>p.Status!=null)} / {state.Peers.Length} reachable";
        warning.Text=state?.Warning??"";
        warning.IsVisible=warning.Text.Length>0;
        var s=state?.Stage;
        if (page is 0 or 1)
        {
            stageTitle.Text=s?.Width>0?$"{s.Show}   /   {s.Dancers.Length} active":"Stage";
            stageDetail.Text=s==null?"No confirmed stage available":s.Width==0?"No choreography yet":
                $"{s.Width} × {s.Depth} mm    •    {s.Formations.Length} formation{(s.Formations.Length==1?"":"s")}    "+string.Join("    ",s.Formations);
            plot.Show(s);
            AutomationProperties.SetName(plot,s==null?"Stage unavailable":
                $"{s.Show} in millimetres. "+string.Join(". ",s.Dancers.Select(d=>$"{d.Id} at {d.X}, {d.Y}")));
            if(page==1)
                Title=$"ChoreoLog   /   Studio   /   {(s==null?"Waiting for quorum":s.Width==0?"Ready to create":s.Show+" · "+s.Dancers.Length+" active")}";
            if(s?.Width>0)
            {
                if(show.Text!=s.Show) show.Text=s.Show;
                if(action.SelectedIndex==0) action.SelectedIndex=1;
            }
            else if(s?.Width==0) action.SelectedIndex=0;
            action.IsEnabled=s?.Width>0 && vm.Uncertain==null && !busy;
            UpdateFields();
            show.IsReadOnly=s?.Width>0;
            reviewed.IsVisible=vm.ExpiredOperation!=null;
            reviewed.IsEnabled=!busy && s!=null;
            send.IsEnabled=!busy && s!=null && !reviewed.IsVisible;
            send.Content=vm.Uncertain==null?"Submit command":"Retry same operation";
        }
        if (page==0 && state!=null)
        {
            var table=Stack(Row("1.3*,*,*,*,*,*",new[]{"ENDPOINT","ROLE","TERM","COMMIT","LAG","LOG END"}.Select(v=>Txt(v,11,Muted,true)).ToArray()));
            foreach(var p in state.Peers)
            {
                var v=p.Status;
                var lag=n==null||v==null||n.CommitIndex<v.CommitIndex?"—":(n.CommitIndex-v.CommitIndex).ToString();
                table.Children.Add(Row("1.3*,*,*,*,*,*",Txt($"{v?.NodeId??"—"}  ·  {p.Port}",13,Ink,true),
                    Txt(v?.Role??p.Error??"Offline",13,v?.Role=="leader"?Mint:v==null?Violet:Ink),
                    Txt(v?.Term.ToString()??"—"),Txt(v?.CommitIndex.ToString()??"—"),Txt(lag),Txt(v?.LastLogIndex.ToString()??"—")));
            }
            live.Content=Stack(Row("*,*,*",Stat("Observed leader",n?.NodeId??"—",Mint),
                Stat("Term",n?.Term.ToString()??"—"),Stat("Commit index",n?.CommitIndex.ToString()??"—",Violet)),Card(table));
        }
        if(page==2 && state!=null)
        {
            PaintTimeline(state);
            if(detail.Content==null && vm.Observed.Count>0)
            {
                var snapshots=vm.Observed.ToArray();
                var replay=new StagePlot {Height=310};
                var cursor=new Slider {Minimum=0, Maximum=Math.Max(1,snapshots.Length-1), TickFrequency=1, IsSnapToTickEnabled=true};
                AutomationProperties.SetName(cursor,"Observed stage sample");
                cursor.IsEnabled=snapshots.Length>1;
                replay.Show(snapshots[0]);
                cursor.ValueChanged+=(_,_)=>replay.Show(snapshots[Math.Min((int)cursor.Value,snapshots.Length-1)]);
                detail.Content=Card(Stack(Txt($"Session playback   /   {snapshots.Length} observed states at open",14,Mint),cursor,replay));
            }
        }
        if(page==3)
        {
            var m=state?.Metrics;
            var r=state?.Recovery;
            var gateway="Gateway timing unavailable";
            if(m!=null && m.SubmitCumulative.Count==m.SubmitUpperUs.Count+1)
            {
                var count=m.SubmitCumulative.Last();
                gateway=$"Leader gateway since startup    •    {count} attempts    •    {m.SubmitErrors} errors";
                if(count>0) gateway+=$"    •    mean {m.SubmitDurationUs/1000d/count:0.00} ms";
            }
            string P(int p)=>vm.Latencies.Count>0?$"{vm.Percentile(p):0.00} ms":"—";
            var bars=new StackPanel{Orientation=Orientation.Horizontal,Height=80,Spacing=2};
            var peak=Math.Max(1,vm.Rates.DefaultIfEmpty().Max());
            foreach(var value in vm.Rates.TakeLast(65))
                bars.Children.Add(new Border{Width=6,Height=Math.Max(1,value/peak*80),Background=Mint,VerticalAlignment=VerticalAlignment.Bottom});
            live.Content=Stack(Txt($"Successful UI command round trips   /   n = {vm.Latencies.Count}",14,Muted),
                Row("*,*,*",Stat("p50",P(50)),Stat("p95",P(95)),Stat("p99",P(99),Violet)),
                Card(Stack(Txt(vm.Rates.Count==0?"Awaiting second sample":$"{vm.Rates.Last():0.00} committed entries / s",19,Mint,true),bars,
                    Txt("Leader commit delta, including no-ops. History resets on leadership change.",13,Muted))),
                Card(Stack(Txt("Leader transport and recovery",16,Ink,true),
                    Txt(gateway,14,Mint),
                    Txt(m==null?"Unavailable":$"Sent  {m.TransportFramesSent}     Received  {m.TransportFramesReceived}     Dropped  {m.TransportDropped}     Snapshot chunks  {m.SnapshotChunksSent}"),
                    Txt(r==null?"No recovery sample":$"Snapshot {r.SnapshotIndex}   /   {r.RecoveryReport}",13,Muted))),Baseline());
        }
        if(page==4)
        {
            var status=labBusy?"Running":labResult??"Ready";
            Title=$"ChoreoLog   /   Recovery lab   /   {status}";
            Control Step(string key,string name)
            {
                bool done=labEvents.Contains(key);
                return Stack(new Border{Height=4,CornerRadius=new CornerRadius(2),Background=done?Mint:Rule},
                    Txt((done?"✓  ":"")+name,13,done?Mint:Muted,true));
            }
            live.Content=Stack(Card(Stack(Txt("ISOLATED REPLICAS    /    "+status.ToUpperInvariant(),12,
                labResult=="Failed"?Violet:Mint,true),
                Row("*,*,*,*",Step("killed","Leader lost"),Step("reelected","Election"),
                    Step("healed","Link restored"),Step("converged","Agreement")))),
                Row("*,*,*",Stat("Election",election),Stat("Write resumed",resumed),Stat("Final commit",finalIndex,Violet)),
                Card(Stack(Txt($"Original receipts recovered    {recoveredIds.Count} / 4",16,Ink,true),
                    Txt(lab.Count==0?"Start an exercise to see live replica events.":
                        string.Join("\n",lab.TakeLast(6).Reverse()),13,Muted))));
        }
    }

    static string Shortcut=>OperatingSystem.IsMacOS()?"⌘":"Ctrl";

    static Control Baseline()
    {
        var path=Path.Combine(AppContext.BaseDirectory,"baseline.jsonl");
        if (!File.Exists(path)) return Txt("No archived baseline installed.");
        var rows=File.ReadLines(path).Select(line=>JsonSerializer.Deserialize<JsonElement>(line))
            .Select((d,i)=>$"Run {i+1}     p50  {d.GetProperty("p50_ms").GetDouble():0.00} ms      p99  {d.GetProperty("p99_ms").GetDouble():0.00} ms      {d.GetProperty("writes_s").GetDouble():0.0} writes/s");
        return Card(Stack(Txt("Archived CLI baseline  /  Apple M5",16,Ink,true),
            Txt("Includes process startup. Different client and backend from this session.",13,Muted),Txt(string.Join("\n",rows))));
    }

    public async Task Submit()
    {
        if (busy || vm.Current?.Stage==null || vm.ExpiredOperation!=null) return;
        busy=true;
        send.IsEnabled=false;
        try
        {
            var op=vm.Uncertain??Station.Command(Actions[action.SelectedIndex],show.Text??"",dancer.Text??"",
                x.IsVisible?int.Parse(x.Text??""):0,y.IsVisible?int.Parse(y.Text??""):0,vm.Current?.Leader?.CommitIndex??0,members.Text??"");
            feedback.Text=$"Sending {op.OperationId}";
            var receipt=await vm.Send(op,lifetime.Token);
            feedback.Text=$"{(receipt.Duplicate?"Recovered":"Committed")} #{receipt.CommittedIndex}   {receipt.StateHash}";
            if(action.SelectedIndex==0) action.SelectedIndex=1;
        }
        catch(Exception ex){feedback.Text=ex.Message;}
        finally{busy=false; Paint();}
    }

    static bool LabEnabled=>Environment.GetEnvironmentVariable("CHOREO_TEST_MODE")=="1" &&
        File.Exists("scripts/demo/elections.py") && Directory.Exists(Environment.GetEnvironmentVariable("CHOREO_BIN"));

    public async Task RunLab()
    {
        if(!LabEnabled || labBusy) return;
        labBusy=true;
        lab.Clear();
        labEvents.Clear();
        recoveredIds.Clear();
        election=resumed=finalIndex="—";
        labResult=null;
        if(page==4) Navigate(4);
        try
        {
            var info=new ProcessStartInfo(OperatingSystem.IsWindows()?"python":"python3"){
                UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,
                ArgumentList={"scripts/demo/elections.py",Environment.GetEnvironmentVariable("CHOREO_BIN")!,"transition"}};
            using var process=Process.Start(info)??throw new InvalidOperationException("Could not start fixture");
            var errors=process.StandardError.ReadToEndAsync();
            while(await process.StandardOutput.ReadLineAsync() is { } line)
            {
                using var record=JsonDocument.Parse(line);
                var item=record.RootElement;
                var kind=item.GetProperty("event").GetString()!;
                labEvents.Add(kind);
                if(kind=="reelected") election=$"{item.GetProperty("observed_ms").GetDouble():0} ms";
                if(kind=="resumed") resumed=$"{item.GetProperty("since_kill_ms").GetDouble():0} ms";
                if(kind=="converged") finalIndex=item.GetProperty("commit").ToString();
                if(kind=="duplicate") recoveredIds.Add(item.GetProperty("operation").GetInt32());
                var fields=item.EnumerateObject().Where(f=>f.Name is "term" or "id" or "index" or "hash" or "node" or "observed_ms");
                lab.Add($"{item.GetProperty("elapsed_ms").GetDouble()/1000:0.000} s     {item.GetProperty("event")}     "+
                    string.Join("     ",fields.Select(f=>$"{f.Name} {f.Value}")));
                if(page==4) Paint();
            }
            await process.WaitForExitAsync();
            var error=await errors;
            if(process.ExitCode!=0) throw new InvalidOperationException("Exercise failed. "+error);
            if(!labEvents.IsSupersetOf(["killed","reelected","resumed","rejoined","isolated","healed","converged"])
                || !recoveredIds.SetEquals([0,1,2,3]))
                throw new InvalidOperationException("Incomplete exercise output");
            labResult="Passed";
        }
        catch(Exception ex){labResult="Failed";lab.Add(ex.Message);}
        finally{labBusy=false;if(page==4) Navigate(4);}
    }

    void UpdateWorkflowActions()
    {
        var ready=!loadingWorkflows && selectedRun!=null && selectedId==workflowId.Text?.Trim();
        release.IsEnabled=ready && waiting;
        cancel.IsEnabled=ready && running;
        refresh.IsEnabled=verify.IsEnabled=!loadingWorkflows;
        foreach(var child in runs.Children.OfType<Button>())
        {
            child.IsEnabled=!loadingWorkflows;
            bool selected=child.Tag is string run && run==selectedRun;
            child.BorderThickness=new Thickness(2);
            child.BorderBrush=selected?Mint:Rule;
        }
    }

    void SetupFlows()
    {
        foreach(var c in new Control[]{workflowText,workflowId,release,cancel,refresh,verify,runs})
            if(c.Parent is Avalonia.Controls.Panel panel) panel.Children.Remove(c);
        detail.Content=Card(Stack(Txt("TEMPORAL   /   CHOREOLOG-V1",12,Mint,true),
            Txt("Use "+Shortcut+"+R to verify recovery through a new workflow.",13,Muted),
            Row("*,Auto,Auto",workflowId,refresh,verify),Row("Auto,Auto",release,cancel),workflowText,
            Txt("RECENT RUNS   /   SELECT TO INSPECT",12,Mint,true),runs));

        if(autoPoll) _=Flows("refresh");
    }
    public string WorkflowReport=>workflowText.Text??"";
    public Task RefreshWorkflows(string id)
    {
        workflowId.Text=id;
        return Flows("refresh");
    }
    async Task Flows(string actionName, string? requestedRun=null)
    {
        if(loadingWorkflows)
        {
            if(actionName!="refresh") workflowText.Text="Refresh in progress. Try again.";
            return;
        }
        var id=workflowId.Text?.Trim()??"";
        var runId=requestedRun??(selectedId==id?selectedRun:null);
        loadingWorkflows=true;
        workflowId.IsReadOnly=actionName!="refresh";
        running=waiting=false;
        UpdateWorkflowActions();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            temporal ??= await TemporalClient.ConnectAsync(new(
                Environment.GetEnvironmentVariable("TEMPORAL_ADDRESS")??"127.0.0.1:7233"){
                    Namespace=Environment.GetEnvironmentVariable("TEMPORAL_NAMESPACE")??"default"
                }).WaitAsync(deadline.Token);

            if(actionName=="verify")
            {
                var index=vm.Current?.Leader?.CommitIndex??throw new InvalidOperationException("No observed leader");
                id="verify-"+Guid.NewGuid().ToString("N");
                verificationId=id;
                workflowId.Text=id;
                if(page==5) Title="ChoreoLog   /   Workflows   /   Checking quorum";
                var started=await temporal.StartWorkflowAsync((RecoveryWorkflow w)=>w.RunAsync(index),
                    new(id,Workflows.Run.Queue)).WaitAsync(deadline.Token);
                runId=started.ResultRunId;
            }
            if(actionName is "release" or "cancel")
            {
                if(runId==null) throw new InvalidOperationException("Select a run first");
                var handle=temporal.GetWorkflowHandle(id,runId);
                var status=await handle.DescribeAsync().WaitAsync(deadline.Token);
                if(status.TaskQueue!=Workflows.Run.Queue) throw new InvalidOperationException("Not a ChoreoLog run");
                if(status.Status!=Temporalio.Api.Enums.V1.WorkflowExecutionStatus.Running)
                    throw new InvalidOperationException("This run is closed. Refresh to inspect its result.");
                var exact=temporal.GetWorkflowHandle(id,status.RunId);
                if(actionName=="cancel") await exact.CancelAsync().WaitAsync(deadline.Token);
                else if(status.WorkflowType==nameof(PerformanceWorkflow))
                    await exact.SignalAsync("release",Array.Empty<object>()).WaitAsync(deadline.Token);
                else throw new InvalidOperationException("Select a PerformanceWorkflow");
            }
            var rows=new List<Button>();
            await foreach(var w in temporal.ListWorkflowsAsync("").WithCancellation(deadline.Token))
            {
                if(w.TaskQueue!=Workflows.Run.Queue) continue;
                var label=$"{w.WorkflowType}   /   {w.Status}   ·   {w.RunId[^Math.Min(8,w.RunId.Length)..]}";
                var row=ButtonFor(label);
                row.Tag=w.RunId;
                row.HorizontalAlignment=HorizontalAlignment.Stretch;
                row.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                row.Content=Stack(Txt(label,14,Mint,true),Txt(w.Id,13));
                AutomationProperties.SetName(row,$"Inspect {label} {w.Id} run {w.RunId}");
                row.Click+=async (_,_)=>{
                    workflowId.Text=w.Id;
                    await Flows("refresh",w.RunId);
                };
                rows.Add(row);
                if(rows.Count>=15) break;
            }
            if(id!=(workflowId.Text?.Trim()??"")) return;
            runs.Children.Clear();
            foreach(var row in rows) runs.Children.Add(row);
            if(rows.Count==0) runs.Children.Add(Txt("No recent runs found.",14,Muted));
            if(id.Length>0)
            {
                var handle=temporal.GetWorkflowHandle(id,runId);
                var status=await handle.DescribeAsync().WaitAsync(deadline.Token);
                if(status.TaskQueue!=Workflows.Run.Queue) throw new InvalidOperationException("Not a ChoreoLog run");
                if(id!=workflowId.Text?.Trim()) return;
                selectedRun=status.RunId;
                selectedId=id;
                var exact=temporal.GetWorkflowHandle(id,status.RunId);
                var snapshot=await exact.QueryAsync<Workflows.Progress>("progress",Array.Empty<object>()).WaitAsync(deadline.Token);
                if(id!=workflowId.Text?.Trim()) return;
                running=status.Status==Temporalio.Api.Enums.V1.WorkflowExecutionStatus.Running;
                waiting=running && status.WorkflowType==nameof(PerformanceWorkflow) && snapshot.Phase=="Waiting for release";
                if(page==5 && id==verificationId && workflowId.Text==id &&
                    status.WorkflowType==nameof(RecoveryWorkflow) && status.Status.ToString()=="Completed" &&
                    snapshot.Phase=="Completed" && snapshot.Completed is [{OperationId:"quorum"} confirmed])
                    Title=$"ChoreoLog   /   Workflows   /   Verified #{confirmed.Index}";
                var phase=snapshot.Phase==status.Status.ToString()?"":$"   /   {snapshot.Phase}";
                var pending=snapshot.Pending==null?"":$"{snapshot.Pending}   {snapshot.Due:u}\n";
                workflowText.Text=$"{status.WorkflowType}   /   {status.Status}{phase}   ·   {snapshot.Completed.Length}/{snapshot.Total}\n"+
                    $"Run {status.RunId}\n"+pending+string.Join("\n",snapshot.Completed.Select(r=>
                        $"{r.OperationId}     #{r.Index}     attempt {r.Attempt}     {r.Hash}"));
            }
            if(page==5 && id.Length==0 && string.IsNullOrWhiteSpace(workflowId.Text))
                Title="ChoreoLog   /   Workflows   /   Ready";
            if(id.Length==0) workflowText.Text="Select a run below or enter an ID and refresh.";
        }
        catch(Exception e)
        {
            if(id!=(workflowId.Text?.Trim()??"")) return;
            workflowText.Text=$"Temporal · {e.Message}";
            if(page==5) Title="ChoreoLog   /   Workflows   /   Check connection or run ID";
            temporal=null;
        }
        finally{loadingWorkflows=false; workflowId.IsReadOnly=false; UpdateWorkflowActions(); refreshed=DateTime.UtcNow;}
    }
}
