using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
                int code = Array.IndexOf(args, "--code") + 1;
                if (code > 0) log.WriteLine("code " + core.Enter(args[code]));
                core.Update(all);
                log.WriteLine("updated, due " + core.Due(true));
                if (args.Contains("--prepare")) { core.Prepare(4); log.WriteLine("prepared"); }
                Bag server = core.State();
                log.WriteLine("server " + (core.Locked ? "locked" : server == null ? "silent" : server.Get("players").Number("online") + "/" + server.Get("players").Number("max")));
                return 0;
            }
            catch (Exception problem) { log.WriteLine("FAILED " + problem); return 1; }
    }
}

/// <summary>The window.</summary>
class Screen
{
    const int SEGMENTS = 32;
    const string ASK = "It is in the Discord, for people who are let in. You can play alone without it.", THANKS = "Saved on this PC, so you do not have to type it in again. Press Play, then choose Multiplayer.";
    static readonly Brush LIT = Paint("#E2552F"), DARK = Paint("#332A28"), GOOD = Paint("#7FBF6A"), BAD = Paint("#8A7F76");

    public readonly Window Window = new Window();
    readonly Grid root;
    readonly Core core;
    readonly string me;
    readonly bool updated;
    readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
    /// <summary>Everything that moves. It stands still while another window is in front, to leave the computer to the game.</summary>
    readonly Storyboard life = new Storyboard { Duration = Duration.Forever };
    readonly SoundPlayer voice = new SoundPlayer(Inside("voice.wav")), yell = new SoundPlayer(Inside("yell.wav"));
    Titan titan;
    int ticks;
    bool busy, muted;

    static Brush Paint(string colour) { var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour)); brush.Freeze(); return brush; }

    static Stream Inside(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

    /// <summary>In the size it is shown in, so that it stays sharp while it moves.</summary>
    static BitmapImage Picture(string name, double width)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = (int)Math.Round(width);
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
        // Smaller screens get all of it, only smaller.
        double fit = core == null ? 1 : Math.Min(1, Math.Min(SystemParameters.WorkArea.Width * .96 / root.Width, SystemParameters.WorkArea.Height * .96 / root.Height));
        double sharp = core == null ? 1.5 : fit * VisualTreeHelper.GetDpi(root).DpiScaleX;
        Find<Image>("wall").Source = Picture("wall.png", root.Width * sharp);
        foreach (string name in new[] { "letters", "crumbs" }) Find<Image>(name).Source = Picture(name + ".png", 516 * sharp);
        foreach (string name in new[] { "fire1", "fire2", "steam1", "steam2" }) Find<Image>(name).Source = Picture(name + ".png", 0);
        Find<Image>("burst1").Source = Find<Image>("steam1").Source;
        Find<Image>("burst2").Source = Find<Image>("steam2").Source;
        Find<Image>("sky").Source = Picture("sky.jpg", 0);
        Animate();
        var bar = Find<System.Windows.Controls.Primitives.UniformGrid>("Bar");
        for (int i = 0; i < SEGMENTS; i++) bar.Children.Add(new Rectangle { Margin = new Thickness(0, 0, 2, 0), Fill = DARK });
        Memory(Remembered());
        Mute(core != null && File.Exists(MuteFile()));
        Find<TextBlock>("CodeSays").Text = ASK;
        Server(null, false, false);
        if (core == null) return;

        Window.Title = "Shingeki no Block";
        Window.Content = new Viewbox { Child = root };
        Window.WindowStyle = WindowStyle.None;
        Window.ResizeMode = ResizeMode.CanMinimize;
        Window.Background = Brushes.Black;
        Window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Window.Width = root.Width * fit;
        Window.Height = root.Height * fit;
        Window.Icon = BitmapFrame.Create(Inside("icon.ico"));

        Find<Border>("Drag").MouseLeftButtonDown += delegate(object from, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) Window.DragMove(); };
        Find<Button>("Mute").Click += delegate
        {
            Mute(!muted);
            if (muted) File.WriteAllText(MuteFile(), ""); else File.Delete(MuteFile());
        };
        Find<Button>("Min").Click += delegate { Window.WindowState = WindowState.Minimized; };
        Find<Button>("Close").Click += delegate { Window.Close(); };
        Find<Button>("Options").Click += delegate { Border panel = Find<Border>("Panel"); panel.Visibility = panel.IsVisible ? Visibility.Collapsed : Visibility.Visible; };
        Find<Button>("Unlock").Click += delegate { Find<Border>("Panel").Visibility = Visibility.Visible; Find<TextBox>("Code").Focus(); };
        Find<TextBox>("Code").TextChanged += async delegate
        {
            string code = Find<TextBox>("Code").Text;
            if (code.Count(char.IsLetterOrDigit) < 16) { Find<TextBlock>("CodeSays").Text = ASK; return; }
            if (!core.Enter(code)) { Find<TextBlock>("CodeSays").Text = "That is not the code. Look in the Discord for the newest one."; return; }
            Find<TextBlock>("CodeSays").Text = THANKS;
            await Ask();
        };
        Find<Slider>("Memory").ValueChanged += delegate { Memory((int)Find<Slider>("Memory").Value); File.WriteAllText(MemoryFile(), "" + (int)Find<Slider>("Memory").Value); };
        Find<Button>("Folder").Click += delegate { Process.Start("explorer.exe", "\"" + core.Game + "\""); };
        Find<Button>("Repair").Click += async delegate { Find<Border>("Panel").Visibility = Visibility.Collapsed; await Work(false, true, true); };
        Find<Button>("Go").Click += async delegate { await Work(true, true); };
        // Shown while it works, so a word from whatever thread does the work comes back to this one.
        core.Report = (what, far) => Window.Dispatcher.BeginInvoke((Action)(() => { if (busy) Say(what, far < 0 ? "" : (int)(far * 100) + "%", far); }));
        // Not for people who have told Windows that they want no animations, nor where the processor would have to draw it all.
        if (SystemParameters.ClientAreaAnimation && RenderCapability.Tier >> 16 > 0)
        {
            Window.Activated += delegate { life.Resume(root); };
            Window.Deactivated += delegate { life.Pause(root); };
            titan.Yells = () => Play(yell);
        }
        else
        {
            // Where it stands still it yells once, after the voice.
            var after = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            after.Tick += delegate { after.Stop(); Play(yell); };
            Window.Loaded += delegate { after.Start(); };
        }
        clock.Tick += async delegate
        {
            // Everybody who has it open hears of an update within five minutes.
            if (++ticks % 10 == 0 && !busy) await Work(false, false);
            await Ask();
        };
        Window.Loaded += async delegate { Play(voice); clock.Start(); await Work(false, false); await Ask(); };
    }

    // ---- what moves

    /// <summary>One value of one thing, there and back or round and round.</summary>
    void Move(UIElement what, string which, double from, double to, double seconds, double ahead, bool back)
    {
        var move = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { AutoReverse = back, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-ahead) };
        if (back) move.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
        Add(what, which, move);
    }

    /// <summary>How well it is seen, at even steps.</summary>
    void Fade(UIElement what, double seconds, double ahead, params double[] steps)
    {
        var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-ahead) };
        for (int i = 0; i < steps.Length; i++) fade.KeyFrames.Add(new LinearDoubleKeyFrame(steps[i], KeyTime.FromPercent(i / (steps.Length - 1.0))));
        Add(what, "Opacity", fade);
    }

    /// <summary>What goes with the roar: pairs of a second in the titan's round and the value then.</summary>
    void Roar(UIElement what, string which, params double[] pairs)
    {
        var move = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(Titan.ROUND), RepeatBehavior = RepeatBehavior.Forever };
        for (int i = 0; i < pairs.Length; i += 2) move.KeyFrames.Add(new LinearDoubleKeyFrame(pairs[i + 1], TimeSpan.FromSeconds(pairs[i])));
        Add(what, which, move);
    }

    void Add(UIElement what, string which, Timeline move)
    {
        Storyboard.SetTarget(move, what);
        Storyboard.SetTargetProperty(move, new PropertyPath(which));
        life.Children.Add(move);
    }

    void Animate()
    {
        const string X = "RenderTransform.X", Y = "RenderTransform.Y";
        titan = new Titan(Inside("titan.bin"), Picture("skin.png", 0));
        Find<Grid>("Titan").Children.Add(titan);
        var now = new DoubleAnimation(0, 600 * Titan.ROUND, TimeSpan.FromSeconds(600 * Titan.ROUND)) { RepeatBehavior = RepeatBehavior.Forever };
        Storyboard.SetTarget(now, titan);
        Storyboard.SetTargetProperty(now, new PropertyPath(Titan.NowProperty));
        life.Children.Add(now);
        // Two clouds take turns: one comes while the other goes, and jumps back unseen.
        foreach (string name in new[] { "fire1", "fire2", "steam1", "steam2" })
        {
            bool fire = name[0] == 'f';
            double turn = fire ? 5 : 9, ahead = name.EndsWith("1") ? turn / 2 : 0;
            Image cloud = Find<Image>(name);
            cloud.RenderTransform = new TranslateTransform();
            Move(cloud, X, fire ? -26 : 60, fire ? 26 : -60, turn, ahead, false);
            Move(cloud, Y, fire ? 58 : 26, fire ? -58 : -26, turn, ahead, false);
            if (fire) Fade(cloud, turn, ahead, 0, .34, .8, .66, 1, .74, .8, .3, 0);
            else Fade(cloud, turn, ahead, 0, 1, 0);
        }
        Roar(Find<Rectangle>("blaze"), "Opacity", 0, 0, 7.3, 0, 8.1, 1, 8.8, .8, 9.5, .95, 10.2, .75, 12, 0, 16, 0);
        foreach (string name in new[] { "burst1", "burst2" })
        {
            Image burst = Find<Image>(name);
            double late = name == "burst1" ? 0 : .7, side = late == 0 ? 1 : -1;
            burst.RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new TranslateTransform() } };
            Roar(burst, "RenderTransform.Children[0].ScaleX", 0, side, 7.4 + late, side, 13 + late, side * 1.7);
            Roar(burst, "RenderTransform.Children[0].ScaleY", 0, 1, 7.4 + late, 1, 13 + late, 1.9);
            Roar(burst, "RenderTransform.Children[1].Y", 0, 50, 7.4 + late, 50, 8.6 + late, -40, 13 + late, -150);
            Roar(burst, "Opacity", 0, 0, 7.4 + late, 0, 8.2 + late, 1, 9.6 + late, .8, 13 + late, 0);
        }
        // Steam shoots from the mouth and off the shoulders: across, up, how large, when.
        var white = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(120, 255, 226, 206), 0), new GradientStop(Color.FromArgb(52, 246, 196, 170), .5), new GradientStop(Color.FromArgb(0, 230, 160, 130), 1) } };
        white.Freeze();
        Canvas steam = Find<Canvas>("Steam");
        for (int i = 0; i < 26; i++)
        {
            bool mouth = i < 8;
            double side = i % 2 * 2 - 1, away = mouth ? 0 : 110 + i * 41 % 260, from = 7.6 + i * 7 % 26 * .10, last = 1.5 + i * 5 % 7 * .22, size = mouth ? 90 : 130 + i * 29 % 90;
            var puff = new Ellipse { Width = size, Height = size * .8, Fill = white, Opacity = 0, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new TranslateTransform() } } };
            Canvas.SetLeft(puff, 814 + side * away - size / 2);
            Canvas.SetTop(puff, (mouth ? 318 : 330 + away * .16) - size * .4);
            steam.Children.Add(puff);
            Roar(puff, "RenderTransform.Children[0].ScaleX", 0, .3, from, .3, from + last, mouth ? 2.4 : 2);
            Roar(puff, "RenderTransform.Children[0].ScaleY", 0, .3, from, .3, from + last, 2);
            Roar(puff, "RenderTransform.Children[1].X", 0, 0, from, 0, from + last * .4, side * (mouth ? 120 : 24), from + last, side * (mouth ? 210 : 60));
            Roar(puff, "RenderTransform.Children[1].Y", 0, 0, from, 0, from + last * .4, mouth ? 14 : -90, from + last, mouth ? -30 : -190);
            Roar(puff, "Opacity", 0, 0, from, 0, from + .18, .95, from + last * .5, .6, from + last, 0);
        }
        Image wall = Find<Image>("wall");
        wall.RenderTransform = new TranslateTransform();
        var shake = new System.Collections.Generic.List<double> { 0, 0, 7.6, 0 };
        for (int i = 1; i < 40; i++) shake.AddRange(new[] { 7.6 + i * .07, (i % 2 * 2 - 1) * 2.4 * Math.Sin(Math.PI * i / 40) });
        shake.AddRange(new[] { 10.4, 0.0 });
        Roar(wall, Y, shake.ToArray());

        Image crumbs = Find<Image>("crumbs");
        crumbs.RenderTransform = new TransformGroup { Children = { new RotateTransform(), new TranslateTransform() } };
        Move(crumbs, "RenderTransform.Children[0].Angle", -4, 5, 4.3, 1, true);
        Move(crumbs, "RenderTransform.Children[1].Y", 2, -5, 2.9, 0, true);
        Move(crumbs, "RenderTransform.Children[1].X", -1, 4, 3.7, 2, true);

        var dice = new Random(7);
        Canvas embers = Find<Canvas>("Embers");
        for (int i = 0; i < 170; i++)
        {
            double size = new[] { 1.4, 1.9, 1.9, 2.8, 2.8, 4.1 }[dice.Next(6)], seconds = 19 - size * 2.4 - dice.NextDouble() * 5, ahead = dice.NextDouble() * seconds, bright = .35 + dice.NextDouble() * .6;
            var ember = new Rectangle { Width = size, Height = size, Fill = new SolidColorBrush(Color.FromRgb(255, (byte)dice.Next(120, 210), 90)), RenderTransform = new TranslateTransform() };
            ember.Fill.Freeze();
            Canvas.SetLeft(ember, 1180 * (.66 + .24 * Math.Sqrt(-2 * Math.Log(1 - dice.NextDouble())) * Math.Cos(2 * Math.PI * dice.NextDouble())));
            embers.Children.Add(ember);
            Move(ember, Y, 600, -10, seconds, ahead, false);
            Move(ember, X, -8 - dice.Next(16), 8 + dice.Next(16), 2 + dice.NextDouble() * 3, dice.NextDouble() * 5, true);
            Fade(ember, seconds, ahead, 0, bright, bright * .6, bright, bright * .7, bright, bright * .5, 0);
        }
        // The roar throws sparks up from behind the wall.
        for (int i = 0; i < 46; i++)
        {
            double size = 2 + dice.NextDouble() * 3, from = 7.5 + dice.NextDouble() * 1.8, last = 1.6 + dice.NextDouble() * 1.8, across = (dice.NextDouble() - .5) * 760, up = 170 + dice.NextDouble() * 300;
            var spark = new Rectangle { Width = size, Height = size, Fill = new SolidColorBrush(Color.FromRgb(255, (byte)dice.Next(150, 225), 110)), RenderTransform = new TranslateTransform(), Opacity = 0 };
            spark.Fill.Freeze();
            Canvas.SetLeft(spark, 814 + (dice.NextDouble() - .5) * 420);
            Canvas.SetTop(spark, 400);
            embers.Children.Add(spark);
            Roar(spark, X, 0, 0, from, 0, from + last, across);
            Roar(spark, Y, 0, 0, from, 0, from + last * .3, -up * .62, from + last * .6, -up, from + last, -up * .8);
            Roar(spark, "Opacity", 0, 0, from, 0, from + .1, 1, from + last * .6, .9, from + last, 0);
        }
        Timeline.SetDesiredFrameRate(life, 30);
        life.Begin(root, true);
        life.Pause(root);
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
        Server(await Task.Run(() => core.State()), core.Known, core.Locked);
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

    const double SHORT = 62;  // three lines
    string reading;  // the version whose news are shown in full

    // One of the news in full and alone, or the beginning of each.
    void Read()
    {
        var all = Find<StackPanel>("News").Children.Cast<Button>().ToList();
        if (!all.Any(item => (string)item.Tag == reading)) reading = null;
        foreach (Button item in all)
        {
            bool open = (string)item.Tag == reading;
            item.Visibility = reading == null || open ? Visibility.Visible : Visibility.Collapsed;
            var lines = ((StackPanel)item.Content).Children.Cast<TextBlock>().ToList();
            // The padding sticks out, so that the words stand where they would without it.
            item.Margin = new Thickness(-10, -7, -10, open ? -7 : 6);
            lines[1].MaxHeight = open ? double.PositiveInfinity : SHORT;
            if (item.Focusable) ((Run)lines[0].Inlines.LastInline).Text = open ? "Show less" : "Show all";
        }
        var room = Find<ScrollViewer>("NewsRoom");
        room.VerticalScrollBarVisibility = reading == null ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
        room.ScrollToTop();
    }

    void News(Bag manifest)
    {
        StackPanel news = Find<StackPanel>("News");
        news.Children.Clear();
        foreach (Bag one in manifest.List("news").Take(3))
        {
            string version = one.Text("version");
            var head = new TextBlock { FontSize = 13, Foreground = Paint("#F2A27F"), Margin = new Thickness(0, 0, 0, 2) };
            head.Inlines.Add("Version " + version + ", " + one.Text("date"));
            var text = new TextBlock { Text = one.Text("text"), FontSize = 15, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.WordEllipsis };
            text.Measure(new Size(news.Width, double.PositiveInfinity));
            bool more = text.DesiredSize.Height > SHORT;
            if (more) { head.Inlines.Add("    "); head.Inlines.Add(new Run { TextDecorations = TextDecorations.Underline }); }
            var both = new StackPanel { Width = news.Width };
            both.Children.Add(head);
            both.Children.Add(text);
            var item = new Button { Style = (Style)root.FindResource("Quiet"), Foreground = Paint("#EDE6DA"), Content = both, Tag = version, IsHitTestVisible = more, Focusable = more };
            item.Click += delegate { reading = reading == version ? null : version; Read(); };
            news.Children.Add(item);
        }
        Read();
        Find<TextBlock>("Version").Text = "Game " + manifest.Text("version") + ", launcher " + Core.VERSION;
    }

    void Server(Bag state, bool known, bool locked)
    {
        Find<Button>("Unlock").Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        Find<StackPanel>("CodeRow").Visibility = known && (core == null || !core.Open) ? Visibility.Visible : Visibility.Collapsed;
        // An empty box would look as if the code had been forgotten. It comes back when there is a new code.
        TextBox code = Find<TextBox>("Code");
        code.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        if (known && !locked) Find<TextBlock>("CodeSays").Text = THANKS;
        else if (locked && Find<TextBlock>("CodeSays").Text == THANKS) { code.Clear(); Find<TextBlock>("CodeSays").Text = ASK; }
        Find<Rectangle>("Dot").Fill = state != null ? GOOD : BAD;
        Find<TextBlock>("Server").Text = state != null ? "Server online" : locked ? "Server locked" : known ? "Server offline" : "No server yet";
        Bag players = state == null ? null : state.Get("players");
        Find<TextBlock>("Players").Text = state != null ? players.Number("online") + " of " + players.Number("max") + " players" : locked ? "You need the join code" : known ? "You can still play alone" : "Play alone for now";
    }

    string MemoryFile() { return System.IO.Path.Combine(core.Home, "memory.txt"); }

    string MuteFile() { return System.IO.Path.Combine(core.Home, "muted.txt"); }

    void Mute(bool quiet)
    {
        muted = quiet;
        if (muted) { voice.Stop(); yell.Stop(); }
        Find<Shape>("Loud").Visibility = muted ? Visibility.Collapsed : Visibility.Visible;
        Find<Shape>("Still").Visibility = muted ? Visibility.Visible : Visibility.Collapsed;
        var button = Find<Button>("Mute");
        button.ToolTip = muted ? "Turn the sound on" : "Mute";
        AutomationProperties.SetName(button, (string)button.ToolTip);
    }

    void Play(SoundPlayer sound) { if (!muted) sound.Play(); }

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
        string tale = string.Join(" ", Enumerable.Repeat("Three jobs to choose from at the headquarters, shops at the market, and pay for every enemy soldier.", 7));
        Bag longer = Bag.Parse("{\"version\":\"0.8.0\",\"news\":[{\"version\":\"0.8.0\",\"date\":\"25 December\",\"text\":\"" + tale + "\"},{\"version\":\"0.7.0\",\"date\":\"25 December\",\"text\":\"The war story.\"},"
            + "{\"version\":\"0.6.0\",\"date\":\"24 December\",\"text\":\"" + tale + tale + "\"}]}");
        for (int i = 0; i < 11; i++)
        {
            var screen = new Screen(null, null, true);
            Button go = screen.Find<Button>("Go");
            screen.News(i < 7 ? sample : longer);
            // 7 as it comes, 8 and 9 after a click on the first and on the third, 10 after a second click
            for (int click = i == 10 ? 2 : i > 7 ? 1 : 0; click > 0; click--)
                ((Button)screen.Find<StackPanel>("News").Children[i == 9 ? 2 : 0]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            screen.Server(i == 1 || i == 3 ? online : null, i == 0 || i == 3 || i > 4, i > 4);
            if (i == 0) { go.Content = "INSTALL"; screen.Say("Ready to install", "About 47 MB. You need your own Minecraft: Java Edition.", -2); }
            if (i == 1) { go.Content = "ONE MOMENT"; go.IsEnabled = false; screen.Say("Downloading version 0.8.0", "58%", .58); }
            if (i == 2) screen.Say("Ready to play", "Version 0.8.0", -2);
            if (i == 3) { screen.Say("Ready to play", "Version 0.8.0", -2); screen.Find<Border>("Panel").Visibility = Visibility.Visible; }
            if (i == 4) screen.Say("That did not work", "Minecraft's own launcher is not on this PC. Get it from minecraft.net/download, sign in once, then press the button again.", -2);
            if (i > 4) screen.Say("Ready to play", "Version 0.8.0", -2);
            if (i == 6) { screen.Mute(true); screen.Find<Border>("Panel").Visibility = Visibility.Visible; screen.Find<TextBox>("Code").Text = "ABCD-EFGH-JK"; }
            screen.life.SeekAlignedToLastTick(screen.root, TimeSpan.FromSeconds(i * 1.7), TimeSeekOrigin.BeginTime);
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
