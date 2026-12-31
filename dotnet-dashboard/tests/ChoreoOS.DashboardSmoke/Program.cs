using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Avalonia.Automation;
using Avalonia;
using Avalonia.Input;
using ChoreoOS.Workflows;
using Temporalio.Client;
using Avalonia.Headless;
using Avalonia.Threading;
using ChoreoOS.Dashboard;
using Choreoos.Management.V1;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

static void Check(bool value, string message)
{
    if (!value) throw new Exception(message);
}

var faulty = new Station(new Ambiguous());
var pending = Station.Command("CREATE_CHOREOGRAPHY","test","",0,0,0,"");
try { await faulty.Send(pending,default); throw new Exception("timeout missing"); }
catch (TimeoutException) { Check(faulty.Uncertain?.Equals(pending)==true,"retry ID lost"); }
try { await faulty.Send(new SubmitCommandRequest{OperationId="other"},default); throw new Exception("retry overwritten"); }
catch (InvalidOperationException) { }
var expired = new Station(new Expired());
try { await expired.Send(pending,default); throw new Exception("expiry missing"); }
catch (InvalidOperationException e) when (e.InnerException is Grpc.Core.RpcException)
{
    Check(expired.Uncertain==null && expired.ExpiredOperation==pending.OperationId,"expired ID lost");
}
try { await expired.Send(pending,default); throw new Exception("expiry ignored"); }
catch (InvalidOperationException e) when (e.InnerException==null) { }
expired.AcknowledgeExpiry();
Check(expired.ExpiredOperation==null && expired.Latencies.Count==0,"false success after expiry");

using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
try { await faulty.Poll(cancelled.Token); throw new Exception("cancellation ignored"); }
catch (OperationCanceledException) { }

var root = Directory.CreateTempSubdirectory("dashboard-smoke").FullName;
var binary = Path.GetFullPath(args[0]);
var ports = Enumerable.Range(0,6).Select(_ => new TcpListener(IPAddress.Loopback,0)).ToArray();
foreach(var l in ports) l.Start();
var endpoints=ports.Select(l=>((IPEndPoint)l.LocalEndpoint).Port).ToArray();
var children = new Dictionary<int,Process>();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(100));
var ct = timeout.Token;

void Launch(int i)
{
    var config=Path.Combine(root,$"{i}.conf");
    var peers=string.Join(",",Enumerable.Range(0,3).Where(j=>i!=j).Select(j=>$"node-{j+1}@127.0.0.1:{endpoints[j]}"));
    File.WriteAllText(config,$"id: node-{i+1}\nleader: node-1\ndata: {Path.Combine(root,$"n{i}")}\n"+
        $"listen: 127.0.0.1:{endpoints[i]}\npeers: {peers}\nelections: true\nconsensus_engine: transition\n"+
        $"heartbeat_ms: 100\nelection_timeout_min: 7\nelection_timeout_max: 14\nrng_seed: {18+7*i}\n");
    var ext=OperatingSystem.IsWindows()?".exe":"";
    ports[i].Stop();
    children[i]=Process.Start(new ProcessStartInfo(Path.Combine(binary,"choreoos-node"+ext))
        { UseShellExecute=false, ArgumentList={config} })!;
    if(!children.ContainsKey(i+3))
    {
        ports[i+3].Stop();
        children[i+3]=Process.Start(new ProcessStartInfo(Path.Combine(binary,"choreoos-management"+ext))
            {UseShellExecute=false,ArgumentList={endpoints[i].ToString(),endpoints[i+3].ToString()}})!;
    }
}
void Kill(int key)
{
    using var p=children[key];
    if(!p.HasExited) p.Kill();
    p.WaitForExit(5000);
    children.Remove(key);
}

try
{
    using var client = new LiveCluster(endpoints.Skip(3).ToArray());
    var vm = new Station(client);
    await vm.Poll(ct);
    Check(vm.Current?.Leader == null && vm.Current?.Stage == null,"offline state should be empty");
    for(int i=0;i<3;i++) Launch(i);
    async Task<Frame> Until(Func<Frame,bool> predicate)
    {
        while(true)
        {
            await vm.Poll(ct);
            if(predicate(vm.Current!)) return vm.Current!;
            await Task.Delay(150,ct);
        }
    }
    await Until(f=>f.Stage!=null);
    async Task<ulong> Send(string type,string id,int x,int y,string members="")
    {
        var command=Station.Command(type,"opening",id,x,y,vm.Current!.Leader!.CommitIndex,members);
        var result=await vm.Send(command,ct);
        Check(result.Committed&&!result.Duplicate,"expected fresh receipt");
        await Until(f=>f.Stage!=null && f.Leader!.CommitIndex>=result.CommittedIndex);
        return result.CommittedIndex;
    }
    // Pump the real Avalonia dispatcher for the same submit path as the button.
    AppBuilder.Configure<App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions {UseHeadlessDrawing=false}).SetupWithoutStarting();
    var window=new ConsoleWindow(vm,false);
    window.Show();
    Dispatcher.UIThread.RunJobs();
    var modifier=OperatingSystem.IsMacOS()?RawInputModifiers.Meta:RawInputModifiers.Control;
    window.KeyPressQwerty(PhysicalKey.Digit2,modifier);
    window.KeyReleaseQwerty(PhysicalKey.Digit2,modifier);
    Dispatcher.UIThread.RunJobs();
    Check(window.Title?.Contains("Ready to create")==true,"Studio shortcut unavailable");
    void Pump(Task task)
    {
        while(!task.IsCompleted)
        {
            ct.ThrowIfCancellationRequested();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
    }
    Pump(window.Submit());
    Pump(Until(f=>f.Stage?.Show=="opening"));
    Check(vm.Latencies.Count==1 && vm.Uncertain==null,"missing Studio receipt");
    async Task Exercise()
    {
    await Send("ADD_DANCER","Maya",3500,4000);
    await Send("ADD_DANCER","Leon",6500,7500);
    await Send("ADD_DANCER","Aria",10000,9000);
    await Send("ADD_DANCER","Theo",13500,7500);
    await Send("ADD_DANCER","Nina",16500,4000);
    await Send("DEFINE_FORMATION","Arc",0,0,"Aria,Leon,Maya,Nina,Theo");
    var old=vm.Current!.Leader!;
    var lost=Array.FindIndex(endpoints,p=>p==vm.Current.Peers.Single(s=>s.Status?.NodeId==old.NodeId).Port)-3;
    var clock=Stopwatch.StartNew();
    Kill(lost);
    await Until(f=>f.Leader!=null && f.Leader.NodeId!=old.NodeId && f.Leader.Term>old.Term && f.Stage!=null);
    Console.WriteLine($"Observed new leader after {clock.ElapsedMilliseconds} ms");
    var index=await Send("MOVE_DANCER","Aria",10000,7500);
    clock.Restart();
    Launch(lost);
    var final=await Until(f=>f.Stage?.Dancers.Length==5 && f.Stage.Dancers.Any(d=>d.Id=="Aria"&&d.Y==7500) &&
        f.Peers.All(s=>s.Status?.CommitIndex==index && s.Status.StateHash==f.Leader?.StateHash));
    Check(final.Stage!.Formations.Length==1 && final.Events.Any(e=>e.Index==index),"missing stage or timeline");
    Console.WriteLine($"PASS dashboard failover {old.NodeId} -> {final.Leader!.NodeId}, index {index}, {final.Leader.StateHash}");
    Console.WriteLine($"Observed rejoin after {clock.ElapsedMilliseconds} ms");
    window.Navigate(2);
    var raw=final.Events.Single(e=>e.Index==index).CanonicalEvent;
    var summary=Timeline.Describe(raw);
    Check(summary.Title.Contains("Moved Aria") && summary.Title.Contains("10000, 7500 mm"),summary.Title);
    Check(Timeline.Describe("schema=9;type=NOOP;tick=0;term=3").Title=="Recorded event","unknown schema");
    Check(Timeline.Describe(raw+";type=NOOP").Title=="Recorded event","duplicate fields");
    var details=window.GetVisualDescendants().OfType<Button>().Single(b=>
        AutomationProperties.GetName(b)==$"Show event {index} details");
    details.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    window.Paint();
    var original=window.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t=>t.Text==raw);
    Check(original.IsVisible,"timeline lost the opened record on refresh");
    details.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Check(!original.IsVisible,"timeline failed to hide the original record");
    Console.WriteLine("PASS timeline summary, verbatim event and refresh");
    if(args.Length>2)
    {
        // Always isolate the task queue from any existing development workers.
        using var local=new TcpListener(IPAddress.Loopback,0);
        local.Start();
        var address=$"127.0.0.1:{((IPEndPoint)local.LocalEndpoint).Port}";
        local.Stop();
        children[6]=Process.Start(new ProcessStartInfo("temporal"){
            UseShellExecute=false, ArgumentList={"server","start-dev","--headless","--ip","127.0.0.1",
            "--port",address.Split(':')[1],"--db-filename",Path.Combine(root,"workflow.sqlite")}})!;
        Environment.SetEnvironmentVariable("TEMPORAL_ADDRESS",address);
        Environment.SetEnvironmentVariable("TEMPORAL_NAMESPACE","default");
        ITemporalClient? temporal=null;
        while(temporal==null)
        {
            try { temporal=await TemporalClient.ConnectAsync(new(address)).WaitAsync(ct); }
            catch(Exception) when(!ct.IsCancellationRequested && !children[6].HasExited){await Task.Delay(250,ct);}
        }
        void Worker()
        {
            var info=new ProcessStartInfo("dotnet"){UseShellExecute=false,ArgumentList={args[2]}};
            info.Environment["CHOREO_PORTS"]=string.Join(",",endpoints.Skip(3));
            children[7]=Process.Start(info)!;
        }
        Worker();
        var op=Station.Command("MOVE_DANCER","opening","Aria",10000,8500,index,"");
        var plan=new RunPlan([new Cue(op.OperationId,op.CanonicalCommand,3000)]);
        var handle=await temporal.StartWorkflowAsync((RehearsalWorkflow w)=>w.RunAsync(plan),
            new(op.OperationId,Run.Queue)).WaitAsync(ct);
        while((await handle.QueryAsync(w=>w.Snapshot()).WaitAsync(ct)).Phase!="Scheduled")
            await Task.Delay(50,ct);
        Kill(7);
        await Task.Delay(3200,ct);
        await vm.Poll(ct);
        Check(vm.Current?.Leader?.CommitIndex==index,"commit while worker absent");
        Worker();
        var progress=await handle.GetResultAsync().WaitAsync(ct);
        var receipt=progress.Completed.Single();
        Check(receipt.OperationId==op.OperationId && receipt.Index==index+1,"workflow receipt");
        var done=await Until(f=>f.Stage?.Dancers.Single(d=>d.Id=="Aria").Y==8500 &&
            f.Peers.All(p=>p.Status?.CommitIndex==receipt.Index && p.Status.StateHash==receipt.Hash));
        var retry=await vm.Send(op,ct);
        Check(retry.Duplicate && retry.CommittedIndex==receipt.Index,"retry was not deduplicated");
        Console.WriteLine($"PASS worker restart, duplicate #{retry.CommittedIndex}, hash {receipt.Hash}");
        window.Navigate(5);
        await window.RefreshWorkflows(op.OperationId);
        Check(window.WorkflowReport.Contains(receipt.Hash),window.WorkflowReport);
        Button Action(string label) => window.GetVisualDescendants().OfType<Button>()
            .Single(b=>b.Content as string==label);
        var release=Action("Release performance");
        var cancel=Action("Cancel selected");
        Check(!release.IsEnabled && !cancel.IsEnabled,"closed execution exposed actions");

        // Reuse the ID. The inspected execution must not silently follow the new run.
        var next=await temporal.StartWorkflowAsync((PerformanceWorkflow w)=>w.RunAsync(plan),
            new(op.OperationId,Run.Queue)).WaitAsync(ct);
        while((await next.QueryAsync(w=>w.Snapshot()).WaitAsync(ct)).Phase!="Waiting for release")
            await Task.Delay(50,ct);
        Button? row=null;
        while(row==null)
        {
            await window.RefreshWorkflows(op.OperationId);
            Check(window.WorkflowReport.Contains(receipt.Hash) && !release.IsEnabled && !cancel.IsEnabled,
                "refresh followed a different run");
            row=window.GetVisualDescendants().OfType<Button>().SingleOrDefault(b=>
                AutomationProperties.GetName(b)?.EndsWith(" run "+next.ResultRunId!)==true);
            if(row==null) await Task.Delay(100,ct);
        }
        row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        while(!release.IsEnabled) await Task.Delay(50,ct);
        Check(cancel.IsEnabled && window.WorkflowReport.Contains(next.ResultRunId!),"wrong run selected");
        release.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var released=await next.GetResultAsync().WaitAsync(ct);
        Check(released.Completed.Single() is {Duplicate:true} duplicate && duplicate.Index==receipt.Index,
            "workflow release applied the edit twice");
        while(!Action("Refresh").IsEnabled) await Task.Delay(50,ct);
        await window.RefreshWorkflows(op.OperationId);
        Check(!release.IsEnabled && !cancel.IsEnabled && window.WorkflowReport.Contains(receipt.Hash),
            "closed performance still actionable");
        var editor=window.GetVisualDescendants().OfType<TextBox>()
            .Single(b=>AutomationProperties.GetName(b)=="Temporal workflow ID");
        editor.Text="uninspected";
        Check(!cancel.IsEnabled && !release.IsEnabled && !window.WorkflowReport.Contains(receipt.Hash),
            "editing retained the previous run");
        await window.RefreshWorkflows(op.OperationId);
        Check(window.WorkflowReport.Contains(next.ResultRunId!),"latest execution not found");
        Console.WriteLine("PASS same-ID run selection, release and original receipt");
    }
    }
    Pump(Exercise());
    Environment.SetEnvironmentVariable("CHOREO_TEST_MODE","1");
    Environment.SetEnvironmentVariable("CHOREO_BIN",binary);
    window.Navigate(4);
    var lab=window.RunLab();
    window.Navigate(0);
    Check(window.GetVisualDescendants().OfType<StagePlot>().Single().Selected==null,
        "Overview must not edit Studio coordinates");
    Pump(lab);
    window.Navigate(4);
    Check(window.Title?.EndsWith("Passed")==true,"isolated recovery lab failed");
    Console.WriteLine("PASS recovery lab completed across navigation");
    if(args.Length>1)
    {
        Directory.CreateDirectory(args[1]);
        foreach(var i in new[]{0,1,2,3,4,5,0})
        {
            window.Navigate(i);
            Dispatcher.UIThread.RunJobs();
            using var frame=window.CaptureRenderedFrame()??throw new Exception("render failed");
            frame.Save(Path.Combine(args[1],$"view-{i}.png"));
        }
    }
    window.Close();
}
finally
{
    foreach(var key in children.Keys.ToArray()) Kill(key);
    foreach(var l in ports) l.Stop();
    Directory.Delete(root,true);
}

sealed class Ambiguous : ICluster
{
    public Task<Frame> Observe(CancellationToken token) => Task.FromCanceled<Frame>(token);
    public Task<SubmitCommandResponse> Submit(SubmitCommandRequest request,CancellationToken token) =>
        Task.FromException<SubmitCommandResponse>(new TimeoutException());
}

sealed class Expired : ICluster
{
    public Task<Frame> Observe(CancellationToken token) => throw new NotSupportedException();
    public Task<SubmitCommandResponse> Submit(SubmitCommandRequest request,CancellationToken token) =>
        Task.FromException<SubmitCommandResponse>(new Grpc.Core.RpcException(
            new Grpc.Core.Status(Grpc.Core.StatusCode.FailedPrecondition,"expired"),
            new Grpc.Core.Metadata { { "choreoos-error-code", "ReceiptExpired" } }));
}
