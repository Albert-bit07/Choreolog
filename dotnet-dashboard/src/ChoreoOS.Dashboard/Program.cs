using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Microsoft.Extensions.DependencyInjection;

namespace ChoreoOS.Dashboard;

public sealed class App : Application
{
    [STAThread]
    public static void Main(string[] args) => AppBuilder.Configure<App>().UsePlatformDetect()
        .WithInterFont().StartWithClassicDesktopLifetime(args);

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var ports = (Environment.GetEnvironmentVariable("CHOREO_PORTS") ?? "7401,7402,7403")
                .Split(',').Select(int.Parse).ToArray();
            var services = new ServiceCollection().AddSingleton(ports).AddSingleton<ICluster, LiveCluster>()
                .AddSingleton<Station>().AddSingleton<ConsoleWindow>().BuildServiceProvider();
            desktop.MainWindow = services.GetRequiredService<ConsoleWindow>();
            desktop.Exit += (_, _) => services.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public sealed class StagePlot : Control
{
    public Stage? Data { get; private set; }
    public Action<int,int>? Selected { get; set; }
    readonly Avalonia.Threading.DispatcherTimer motion=new(){Interval=TimeSpan.FromMilliseconds(16)};
    readonly System.Diagnostics.Stopwatch elapsed=new();
    Dictionary<string,Dancer> origin=[];
    (int X,int Y)? target;
    public void SetTarget((int X,int Y)? value)
    {
        if (target==value) return;
        target=value;
        InvalidateVisual();
    }

    Rect StageBounds(Stage s)
    {
        var w=Bounds.Width;
        var h=Bounds.Height;
        if(w<120 || h<90 || s.Width<=0 || s.Depth<=0) return default;
        var scale=Math.Min((w-90)/s.Width,(h-64)/s.Depth);
        return new Rect((w-s.Width*scale)/2,(h-s.Depth*scale)/2,s.Width*scale,s.Depth*scale);
    }
    public StagePlot()
    {
        motion.Tick+=(_,_)=>{
            if(elapsed.ElapsedMilliseconds>=240) motion.Stop();
            InvalidateVisual();
        };
        ClipToBounds = true;
        PointerPressed += (_, e) =>
        {
            if (Selected==null || Data is not { } s) return;
            var bounds=StageBounds(s);
            var p=e.GetPosition(this);
            if (bounds.Width<=0 || !bounds.Contains(p)) return;
            Selected((int)Math.Round((p.X-bounds.Left)*s.Width/bounds.Width),
                     (int)Math.Round((p.Y-bounds.Top)*s.Depth/bounds.Height));
        };
    }
    public void Show(Stage? stage)
    {
        if(Data!=null && stage!=null && Data.Show==stage.Show &&
            !Data.Dancers.SequenceEqual(stage.Dancers))
        {
            origin=Data.Dancers.ToDictionary(d=>d.Id);
            elapsed.Restart();
            motion.Start();
        }
        else if(stage==null || Data?.Show!=stage.Show) motion.Stop();
        Data = stage;
        InvalidateVisual();
    }
    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        var w = Bounds.Width;
        var h = Bounds.Height;
        var muted = Brush.Parse("#8EA8B0");
        var mint = Brush.Parse("#67EDC2");
        void Label(string value, Point p, IBrush brush, double size=12)
        {
            var text = new FormattedText(value, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default, size, brush);
            dc.DrawText(text, p);
        }
        dc.FillRectangle(Brush.Parse("#0B151E"), new Rect(Bounds.Size), 10);
        if (w < 120 || h < 90) return;
        if (Data is not { Width: >0, Depth: >0 } s)
        {
            Label(Data == null ? "Waiting for quorum-confirmed state" : "Create a choreography to open the stage",
                  new Point(24,h/2-8),muted,15);
            return;
        }
        var bounds=StageBounds(s);
        Point At(double x,double y) => new(bounds.Left+x*bounds.Width/s.Width,
                                            bounds.Top+y*bounds.Height/s.Depth);
        var grid = new Pen(Brush.Parse("#223846"));
        for (double x=0; x<s.Width; x+=Math.Max(1000,s.Width/18))
            dc.DrawLine(grid, At(x,0),At(x,s.Depth));
        for (double y=0; y<s.Depth; y+=Math.Max(1000,s.Depth/12))
            dc.DrawLine(grid,At(0,y),At(s.Width,y));
        dc.DrawRectangle(null,new Pen(Brush.Parse("#456575")),bounds);
        Label("0",bounds.TopLeft-new Point(16,7),muted);
        Label($"{s.Width/1000d:0.#} m",bounds.TopRight+new Point(-25,-22),muted);
        Label($"{s.Depth/1000d:0.#} m",bounds.BottomLeft+new Point(-37,-10),muted);
        Label("AUDIENCE", new Point(w/2-30,bounds.Bottom+10),muted,10);
        Point Position(Dancer d)
        {
            if(!motion.IsEnabled || !origin.TryGetValue(d.Id,out var from)) return At(d.X,d.Y);
            var t=Math.Clamp(elapsed.Elapsed.TotalMilliseconds/240,0,1);
            t=t*t*(3-2*t);
            return At(from.X+(d.X-from.X)*t,from.Y+(d.Y-from.Y)*t);
        }
        var byId = s.Dancers.ToDictionary(d => d.Id);
        foreach (var group in s.Formations)
        {
            var parts=group.Split(':');
            Point? last=null;
            foreach (var id in parts[1].Split(',').Where(byId.ContainsKey).OrderBy(key=>byId[key].X))
                if (byId.TryGetValue(id,out var d))
                {
                    var pos=Position(d);
                    if (last is { } prev) dc.DrawLine(new Pen(Brush.Parse("#B5A0FF"),2),prev,pos);
                    last=pos;
                }
        }
        foreach (var d in s.Dancers)
        {
            var pos=Position(d);
            dc.DrawEllipse(Brush.Parse("#365CEDC2"),null,pos,14,14);
            dc.DrawEllipse(mint,null,pos,6,6);
            Label(d.Id,new Point(Math.Min(w-55,pos.X-12),pos.Y-31),Brushes.White,13);
        }
        if (target is { } mark && Selected!=null &&
            mark.X>=0 && mark.X<=s.Width && mark.Y>=0 && mark.Y<=s.Depth)
            dc.DrawEllipse(null,new Pen(Brushes.White,1.5),At(mark.X,mark.Y),9,9);
    }
}
