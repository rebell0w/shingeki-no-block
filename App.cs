using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("Shingeki no Block")]
[assembly: AssemblyProduct("Shingeki no Block")]
[assembly: AssemblyCompany("rebel")]

static class App
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--headless")) return Headless(args);
        if (args.Length == 2 && args[0] == "--shots") { Screen.Shots(args[1]); return 0; }
        string me = Assembly.GetExecutingAssembly().Location;
        bool first;
        using (new Mutex(true, "ShingekiNoBlockLauncher", out first))
        {
            // The one that was replaced may still be on its way out.
            if (!first && !args.Contains("--updated")) return 0;
            try { File.Delete(me + ".old"); } catch (Exception) { }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.Run(new Screen(new Core(), me, args.Contains("--updated")).Window);
        }
        return 0;
    }

    /// <summary>All the steps without a window or the game, for tests.</summary>
    static int Headless(string[] args)
    {
        var core = new Core();
        bool all = args.Contains("--all");
        using (var log = new StreamWriter(System.IO.Path.Combine(core.Home, "headless.log")) { AutoFlush = true })
            try
            {
                log.WriteLine("reached " + core.Look() + " build " + core.Manifest.Number("build") + " launcher " + Core.VERSION + " due " + core.Due(all));
                if (!args.Contains("--updated") && core.Renew(Assembly.GetExecutingAssembly().Location, "--headless --updated")) { log.WriteLine("renewed"); return 0; }
                core.Update(all);
                log.WriteLine("updated, due " + core.Due(true));
                if (args.Contains("--prepare")) { core.Prepare(4); log.WriteLine("prepared"); }
                Bag server = core.Manifest.Text("server") == "" ? null : Core.Ping(core.Manifest.Text("server"));
                log.WriteLine("server " + (server == null ? "silent" : server.Get("players").Number("online") + "/" + server.Get("players").Number("max")));
                return 0;
            }
            catch (Exception problem) { log.WriteLine("FAILED " + problem); return 1; }
    }
}

/// <summary>The window.</summary>
class Screen
{
    const int SEGMENTS = 32;
    static readonly Brush LIT = Paint("#E2552F"), DARK = Paint("#332A28"), GOOD = Paint("#7FBF6A"), BAD = Paint("#8A7F76");

    public readonly Window Window = new Window();
    readonly Grid root;
    readonly Core core;
    readonly string me;
    readonly bool updated;
    readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
    int ticks;
    bool busy;

    static Brush Paint(string colour) { var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour)); brush.Freeze(); return brush; }

    static Stream Inside(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

    static BitmapImage Picture(string name)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = Inside(name);
        image.EndInit();
        image.Freeze();
        return image;
    }

    T Find<T>(string name) where T : class { return root.FindName(name) as T; }

    public Screen(Core core, string me, bool updated)
    {
        this.core = core;
        this.me = me;
        this.updated = updated;
        root = (Grid)XamlReader.Load(Inside("Window.xaml"));
        Find<Image>("Art").Source = Picture("art.jpg");
        Find<Image>("Logo").Source = Picture("logo.png");
        var bar = Find<System.Windows.Controls.Primitives.UniformGrid>("Bar");
        for (int i = 0; i < SEGMENTS; i++) bar.Children.Add(new Rectangle { Margin = new Thickness(0, 0, 2, 0), Fill = DARK });
        Memory(Remembered());
        Server(null, false);
        if (core == null) return;

        Window.Title = "Shingeki no Block";
        Window.Content = new Viewbox { Child = root };
        Window.WindowStyle = WindowStyle.None;
        Window.ResizeMode = ResizeMode.CanMinimize;
        Window.Background = Brushes.Black;
        Window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Smaller screens get all of it, only smaller.
        double fit = Math.Min(1, Math.Min(SystemParameters.WorkArea.Width * .96 / root.Width, SystemParameters.WorkArea.Height * .96 / root.Height));
        Window.Width = root.Width * fit;
        Window.Height = root.Height * fit;
        Window.Icon = BitmapFrame.Create(Inside("icon.ico"));

        Find<Border>("Drag").MouseLeftButtonDown += delegate(object from, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) Window.DragMove(); };
        Find<Button>("Min").Click += delegate { Window.WindowState = WindowState.Minimized; };
        Find<Button>("Close").Click += delegate { Window.Close(); };
        Find<Button>("Options").Click += delegate { Border panel = Find<Border>("Panel"); panel.Visibility = panel.IsVisible ? Visibility.Collapsed : Visibility.Visible; };
        Find<Slider>("Memory").ValueChanged += delegate { Memory((int)Find<Slider>("Memory").Value); File.WriteAllText(MemoryFile(), "" + (int)Find<Slider>("Memory").Value); };
        Find<Button>("Folder").Click += delegate { Process.Start("explorer.exe", "\"" + core.Game + "\""); };
        Find<Button>("Repair").Click += async delegate { Find<Border>("Panel").Visibility = Visibility.Collapsed; await Work(false, true, true); };
        Find<Button>("Go").Click += async delegate { await Work(true, true); };
        // Shown while it works, so a word from whatever thread does the work comes back to this one.
        core.Report = (what, far) => Window.Dispatcher.BeginInvoke((Action)(() => { if (busy) Say(what, far < 0 ? "" : (int)(far * 100) + "%", far); }));
        clock.Tick += async delegate
        {
            // Everybody who has it open hears of an update within five minutes.
            if (++ticks % 10 == 0 && !busy) await Work(false, false);
            await Ask();
        };
        Window.Loaded += async delegate { clock.Start(); await Work(false, false); await Ask(); };
    }

    // ---- what it does

    /// <summary>Looks for updates and installs them, and starts the game when that is what was asked for. The first install waits for a click.</summary>
    async Task Work(bool play, bool asked, bool all = false)
    {
        if (busy) return;
        busy = true;
        Button go = Find<Button>("Go");
        go.IsEnabled = false;
        go.Content = "ONE MOMENT";
        if (asked || core.Manifest == null) Say("Looking for updates", "", -1);
        int memory = (int)Find<Slider>("Memory").Value;
        try
        {
            bool reached = await Task.Run(() => core.Look());
            if (core.Manifest == null) throw new Trouble("The update server cannot be reached. Check your connection and try again.");
            News(core.Manifest);
            if (!updated && await Task.Run(() => core.Renew(me, "--updated"))) { Window.Close(); return; }
            if (core.Fresh && !asked)
            {
                go.Content = "INSTALL";
                Say("Ready to install", "About " + (core.Manifest.List("files").Sum(file => file.Number("size")) >> 20) + " MB. You need your own Minecraft: Java Edition.", -2);
                return;
            }
            bool changed = await Task.Run(() => { if (!core.Due(all)) return false; core.Update(all); return true; });
            if (play)
            {
                Official official = await Task.Run(() => core.Prepare(memory));
                if (official.Exe != null) Process.Start(new ProcessStartInfo(official.Exe, official.Arguments) { UseShellExecute = true });
                Say("Press Play in the Minecraft window", "Shingeki no Block is already selected there.", -2);
            }
            else if (reached) Say(changed ? "Updated to version " + core.Manifest.Text("version") : "Ready to play", "Version " + core.Manifest.Text("version"), -2);
            else Say("Ready to play", "Updates cannot be reached right now, so this is the version you had.", -2);
            go.Content = "PLAY";
        }
        catch (Exception problem)
        {
            Say(problem is Trouble ? "That did not work" : "Something went wrong", problem.Message, -2);
            go.Content = core.Fresh ? "INSTALL" : "PLAY";
        }
        finally
        {
            busy = false;
            go.IsEnabled = true;
        }
    }

    async Task Ask()
    {
        string address = core.Manifest == null ? "" : core.Manifest.Text("server");
        Server(address == "" ? null : await Task.Run(() => Core.Ping(address)), address != "");
    }

    // ---- what it shows

    /// <summary>Progress from 0 to 1, less than 0 for something without a measure, -2 for nothing going on.</summary>
    void Say(string what, string more, double far)
    {
        Find<TextBlock>("Status").Text = what;
        TextBlock detail = Find<TextBlock>("Detail");
        detail.Text = more;
        detail.Visibility = more == "" ? Visibility.Collapsed : Visibility.Visible;
        var bar = Find<System.Windows.Controls.Primitives.UniformGrid>("Bar");
        bar.Visibility = far >= 0 ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < SEGMENTS; i++) ((Rectangle)bar.Children[i]).Fill = i < Math.Round(far * SEGMENTS) ? LIT : DARK;
    }

    void News(Bag manifest)
    {
        StackPanel news = Find<StackPanel>("News");
        news.Children.Clear();
        foreach (Bag one in manifest.List("news").Take(3))
        {
            news.Children.Add(new TextBlock { Text = "Version " + one.Text("version") + ", " + one.Text("date"), FontSize = 13, Foreground = Paint("#F2A27F"), Margin = new Thickness(0, 0, 0, 2) });
            news.Children.Add(new TextBlock { Text = one.Text("text"), FontSize = 15, TextWrapping = TextWrapping.Wrap, MaxHeight = 62, TextTrimming = TextTrimming.WordEllipsis, Margin = new Thickness(0, 0, 0, 13) });
        }
        Find<TextBlock>("Version").Text = "Game " + manifest.Text("version") + ", launcher " + Core.VERSION;
    }

    void Server(Bag state, bool known)
    {
        Find<Rectangle>("Dot").Fill = state != null ? GOOD : BAD;
        Find<TextBlock>("Server").Text = state != null ? "Server online" : known ? "Server offline" : "No server yet";
        Bag players = state == null ? null : state.Get("players");
        Find<TextBlock>("Players").Text = state != null ? players.Number("online") + " of " + players.Number("max") + " players" : known ? "You can still play alone" : "Play alone for now";
    }

    string MemoryFile() { return System.IO.Path.Combine(core.Home, "memory.txt"); }

    int Remembered()
    {
        int kept;
        return core != null && File.Exists(MemoryFile()) && int.TryParse(File.ReadAllText(MemoryFile()), out kept) ? Math.Max(3, Math.Min(12, kept)) : 4;
    }

    void Memory(int much)
    {
        Find<Slider>("Memory").Value = much;
        Find<TextBlock>("MemoryText").Text = much + " GB";
    }

    // ---- pictures of it, for checking by eye

    public static void Shots(string folder)
    {
        Bag sample = Bag.Parse("{\"version\":\"0.8.0\",\"news\":[{\"version\":\"0.8.0\",\"date\":\"25 December\",\"text\":\"Wagons carry food and timber between the towns, and the people rebuild what was broken.\"},"
            + "{\"version\":\"0.7.0\",\"date\":\"25 December\",\"text\":\"The war story: eight chapters from the first red flare to the last battle.\"}]}");
        Bag online = Bag.Parse("{\"players\":{\"online\":3,\"max\":20}}");
        for (int i = 0; i < 5; i++)
        {
            var screen = new Screen(null, null, true);
            Button go = screen.Find<Button>("Go");
            screen.News(sample);
            screen.Server(i == 1 || i == 3 ? online : null, i == 0);
            if (i == 0) { go.Content = "INSTALL"; screen.Say("Ready to install", "About 47 MB. You need your own Minecraft: Java Edition.", -2); }
            if (i == 1) { go.Content = "ONE MOMENT"; go.IsEnabled = false; screen.Say("Downloading version 0.8.0", "58%", .58); }
            if (i == 2) screen.Say("Ready to play", "Version 0.8.0", -2);
            if (i == 3) { screen.Say("Ready to play", "Version 0.8.0", -2); screen.Find<Border>("Panel").Visibility = Visibility.Visible; }
            if (i == 4) screen.Say("That did not work", "Minecraft's own launcher is not on this PC. Get it from minecraft.net/download, sign in once, then press the button again.", -2);
            screen.root.Measure(new Size(1180, 700));
            screen.root.Arrange(new Rect(0, 0, 1180, 700));
            screen.root.UpdateLayout();
            screen.root.Dispatcher.Invoke((Action)delegate { }, DispatcherPriority.ApplicationIdle);
            var picture = new RenderTargetBitmap(1770, 1050, 144, 144, PixelFormats.Pbgra32);
            picture.Render(screen.root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using (FileStream to = File.Create(System.IO.Path.Combine(folder, "launcher_" + i + ".png"))) png.Save(to);
        }
    }
}
