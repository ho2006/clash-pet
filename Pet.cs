using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyVersion("0.2.2.0")]
[assembly: AssemblyProduct("Clash Pet · Mica")]
[assembly: AssemblyCopyright("Copyright (c) 2026 ho2006 and Clash Pet contributors")]

namespace ClashPet {
    // Mica: original pixel cat with a dark terminal face. No external artwork.
    public sealed class PixelPet : FrameworkElement {
        public int Frame;
        public bool Online;
        static readonly string[] Sprite = {
            "    aa              aa    ",
            "    aba            aba    ",
            "    abba          abba    ",
            "    abbbbaaaaaabbbbba    ",
            "   abbbbbbbbbbbbbbbbba   ",
            "  abbbbbbbbbbbbbbbbbbba  ",
            "  abbbccccccccccccbbbba  ",
            "  abbccccccccccccccbbba  ",
            "  abbccffccccccffccbbba  ",
            "  abbccffccccccffccbbba  ",
            "  abbccccccccccccccbbba  ",
            "  abbccccccccccccccbbba  ",
            "  abbcccdccccccdcccbbba  ",
            "  abbbccccffffccccbbbba  ",
            "   abbbccccccccccbbbba   ",
            "   aabbbbbbbbbbbbbbaa   ",
            "    aaaaabbbbbbaaaaa    ",
            "  aaabbbbbaaaabbbbbaaa  ",
            "  abbbabbbaffabbbabbba  ",
            "   aaaabbbaffabbbaaaa   ",
            "      abbbbbbbbba       ",
            "       aaaaaaaa         ",
            "      abba  abba        ",
            "      aaaa  aaaa        "
        };
        static readonly Dictionary<char, Brush> Palette = new Dictionary<char, Brush> {
            {'a', Brush("#7864BF")}, {'b', Brush("#C5B8F4")},
            {'c', Brush("#272638")}, {'d', Brush("#A688D0")}, {'f', Brush("#A4E8D3")}
        };
        internal static Brush Brush(string hex) { var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); brush.Freeze(); return brush; }
        protected override void OnRender(DrawingContext dc) {
            double x = Math.Round((ActualWidth - 104) / 2), y = 16 + (Frame % 16 < 8 ? 0 : -4);
            bool blink = Frame % 40 >= 37;
            for (int row = 0; row < Sprite.Length; row++) for (int col = 0; col < Sprite[row].Length; col++) {
                char pixel = Sprite[row][col]; if (pixel == ' ') continue;
                if (blink && row == 8 && pixel == 'f') pixel = 'c';
                Brush brush = pixel == 'f' && !Online ? Brush("#DDAA78") : Palette[pixel];
                dc.DrawRectangle(brush, null, new Rect(x + col * 4, y + row * 4, 4, 4));
            }
        }
    }

    public sealed class Preferences {
        public string Address = "";
        public string ProtectedSecret = "";
        public string Group = "";
        public double Left = -1, Top = -1;
        public bool Topmost = true;
        public bool Compact;
    }

    public sealed class PetApp {
        Window window;
        PixelPet pet = new PixelPet();
        Preferences prefs = new Preferences();
        Dictionary<string, object> proxies = new Dictionary<string, object>();
        DispatcherTimer refresh, animation;
        bool busy, closed;
        int generation;
        string mode = "";
        StatusSnapshot snapshot = new StatusSnapshot();
        System.Windows.Forms.NotifyIcon tray;
        MenuItem copyItem;
        static readonly string PrefPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClashPet", "settings.json");
        T Find<T>(string name) where T : class { return window.FindName(name) as T; }

        [STAThread]
        public static int Main(string[] args) {
            try {
                if (args.Contains("--help")) {
                    Console.WriteLine("ClashPet [--status [--output FILE] | --self-test | --probe | --preview]\n--status: read-only, redacted JSON; exit 0 online, 2 unavailable. Honors saved connection settings."); return 0;
                }
                if (args.Contains("--status")) {
                    StatusSnapshot state;
                    try { var settings = LoadPreferences(); state = Api.ReadStatus(Connection(settings), settings.Group).GetAwaiter().GetResult(); }
                    catch { state = new StatusSnapshot { Error = "configuration_unavailable" }; }
                    string json = state.Report();
                    int output = Array.IndexOf(args, "--output");
                    if (output >= 0) {
                        if (output + 1 >= args.Length) throw new ArgumentException("--output requires a file path");
                        File.WriteAllText(args[output + 1], json, new UTF8Encoding(false));
                    }
                    Console.WriteLine(json); return state.Online ? 0 : 2;
                }
                if (args.Contains("--self-test")) { Api.SelfTest(); File.WriteAllText("self-test-result.txt", "PASS: units, YAML scalars, local endpoint validation, nested proxies, cycles, HTTP bodies, streaming frames; authenticated HTTP and named-pipe integration (/configs, /proxies, /traffic)\n"); return 0; }
                if (args.Contains("--probe")) {
                    var endpoint = Endpoint.Discover();
                    var config = Api.Get(endpoint, "/configs").GetAwaiter().GetResult();
                    var proxy = Api.Get(endpoint, "/proxies").GetAwaiter().GetResult();
                    var traffic = Api.Get(endpoint, "/traffic").GetAwaiter().GetResult();
                    File.WriteAllText("probe-result.txt", "Connected via " + (endpoint.Pipe.Length > 0 ? "named pipe" : "HTTP") + "; mode=" + Api.Str(config, "mode") + "; proxy data=" + proxy.ContainsKey("proxies") + "; traffic=" + traffic.ContainsKey("down")); return 0;
                }
                bool first;
                using (var mutex = new System.Threading.Mutex(true, "Local\\ClashPet.Desktop", out first)) {
                    if (!first && !args.Contains("--preview")) return 0;
                    var app = new Application();
                    var controller = new PetApp(); controller.Create();
                    if (args.Contains("--preview")) { controller.Preview(); return 0; }
                    app.Run(controller.window); return 0;
                }
            } catch (Exception e) {
                if (args.Length > 0) File.WriteAllText("diagnostic-result.txt", args.Contains("--self-test") ? e.ToString() : e.GetType().Name + ": " + e.Message);
                else MessageBox.Show(e.Message, "Clash Pet");
                return 1;
            }
        }
        void Create() {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Pet.xaml")) window = (Window)XamlReader.Load(stream);
            prefs = LoadPreferences();
            SetCompact(prefs.Compact);
            var area = SystemParameters.WorkArea;
            window.Left = prefs.Left < 0 ? area.Right - window.Width - 28 : Math.Max(area.Left, Math.Min(prefs.Left, area.Right - window.Width));
            window.Top = prefs.Top < 0 ? area.Bottom - window.Height - 22 : Math.Max(area.Top, Math.Min(prefs.Top, area.Bottom - window.Height));
            window.Topmost = prefs.Topmost;
            Find<Grid>("PetHost").Children.Add(pet);
            Find<Grid>("PetHost").MouseLeftButtonDown += (s, e) => {
                if (e.ClickCount == 2) SetCompact(!prefs.Compact);
                else window.DragMove();
            };
            Find<Button>("CompactButton").Click += (s, e) => SetCompact(!prefs.Compact);
            window.KeyDown += (s, e) => { if (e.Key == Key.Escape) window.Close(); if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control) Settings(); };
            var menu = new ContextMenu();
            copyItem = new MenuItem { Header = "复制给 AI" }; copyItem.Click += async (s, e) => await CopyDiagnostic(); menu.Items.Add(copyItem);
            var settings = new MenuItem { Header = "设置…" }; settings.Click += (s, e) => Settings(); menu.Items.Add(settings);
            var top = new MenuItem { Header = "始终置顶", IsCheckable = true, IsChecked = prefs.Topmost }; top.Click += (s, e) => { window.Topmost = top.IsChecked; prefs.Topmost = top.IsChecked; Save(); }; menu.Items.Add(top);
            var quit = new MenuItem { Header = "退出宠物" }; quit.Click += (s, e) => window.Close(); menu.Items.Add(quit); window.ContextMenu = menu;
            refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; refresh.Tick += async (s, e) => await Refresh();
            animation = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) }; animation.Tick += (s, e) => { pet.Frame++; pet.InvalidateVisual(); };
            window.Loaded += async (s, e) => {
                tray = new System.Windows.Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = "Clash Pet · Mica（右键打开菜单）", Visible = true };
                tray.MouseClick += (sender, mouse) => {
                    window.Activate();
                    if (mouse.Button == System.Windows.Forms.MouseButtons.Right) {
                        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; menu.IsOpen = true;
                    }
                };
                animation.Start(); refresh.Start(); await Refresh();
            };
            window.Closed += (s, e) => { closed = true; refresh.Stop(); animation.Stop(); if (tray != null) tray.Dispose(); prefs.Left = window.Left; prefs.Top = window.Top; Save(); };
        }
        static Preferences LoadPreferences() {
            try { return File.Exists(PrefPath) ? new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(PrefPath)) ?? new Preferences() : new Preferences(); }
            catch { return new Preferences(); }
        }
        void SetCompact(bool compact) {
            prefs.Compact = compact;
            Find<Border>("Card").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            window.Height = compact ? 144 : 288;
            if (window.IsLoaded) window.Top = Math.Max(SystemParameters.WorkArea.Top, Math.Min(window.Top, SystemParameters.WorkArea.Bottom - window.Height));
            Find<Button>("CompactButton").Content = compact ? "+" : "−";
            Find<Button>("CompactButton").ToolTip = compact ? "展开状态" : "只显示宠物";
            System.Windows.Automation.AutomationProperties.SetName(Find<Button>("CompactButton"), compact ? "展开状态" : "收起状态");
        }
        async Task CopyDiagnostic() {
            copyItem.IsEnabled = false;
            try {
                await Refresh();
                Clipboard.SetText("请根据以下 Clash Pet 脱敏快照帮助我检查网络配置。只分析现有证据，内核在线不等于互联网可达；请先给出只读排查步骤。节点、策略组、接口地址和密钥均已移除。\n\n" + snapshot.Report());
                if (!closed && tray != null) tray.ShowBalloonTip(2000, "Clash Pet", "诊断已复制，可以粘贴给 AI 助手。", System.Windows.Forms.ToolTipIcon.Info);
            } catch { if (!closed && tray != null) tray.ShowBalloonTip(2000, "Clash Pet", "剪贴板暂不可用，请重试。", System.Windows.Forms.ToolTipIcon.Warning); }
            finally { copyItem.IsEnabled = true; }
        }
        void Save() {
            try { Directory.CreateDirectory(Path.GetDirectoryName(PrefPath)); File.WriteAllText(PrefPath, new JavaScriptSerializer().Serialize(prefs)); }
            catch { Find<TextBlock>("Status").Text = "设置保存失败"; }
        }
        static Endpoint Connection(Preferences settings) {
            if (settings.Address == "") return Endpoint.Discover();
            string secret = settings.ProtectedSecret == "" ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(settings.ProtectedSecret), null, DataProtectionScope.CurrentUser));
            return new Endpoint { Address = Endpoint.ValidateAddress(settings.Address), Secret = secret };
        }
        async Task Refresh() {
            if (busy || closed) return;
            busy = true; int current = generation;
            try {
                var state = await Api.ReadStatus(Connection(prefs), prefs.Group);
                if (closed || current != generation) return;
                snapshot = state; mode = state.Mode; proxies = state.Proxies;
                string status = !state.Online ? "连接中 · 自动重试" : mode == "rule" ? "观察 · " + (state.Group == "" ? "未选择" : state.Group) : "Clash Verge 已连接";
                Update(state.Online, status, !state.Online ? "等待 Clash Verge" : state.Node == "" ? "请在设置中选择策略组" : state.Node, state.Down, state.Up);
                Find<TextBlock>("Status").ToolTip = !state.Online ? "接口暂不可用；后台运行也可能是接口配置或权限问题。点击设置检查。" : status + (mode == "rule" ? "\n规则会分流，此处仅观察所选策略组。" : "\n内核在线不代表系统代理或 TUN 已开启。");
            } catch {
                if (!closed && current == generation) {
                    snapshot = new StatusSnapshot { Error = "configuration_unavailable" };
                    mode = ""; Update(false, "连接配置需要检查", "请打开设置", 0, 0);
                    Find<TextBlock>("Status").ToolTip = "请通过设置检查本地 API。";
                }
            } finally { busy = false; }
        }
        void Update(bool online, string status, string node, double down, double up) {
            pet.Online = online; pet.InvalidateVisual();
            Find<TextBlock>("Status").Text = status;
            Find<System.Windows.Shapes.Ellipse>("StatusDot").Fill = PixelPet.Brush(online ? "#8ADDC8" : "#F3BB73");
            Find<TextBlock>("Node").Text = node; Find<TextBlock>("Node").ToolTip = node;
            Find<TextBlock>("Down").Text = online ? Api.Speed(down) : "— KB/s";
            Find<TextBlock>("Up").Text = online ? Api.Speed(up) : "— KB/s";
            string[] modes = { "global", "rule", "direct" }, names = { "GlobalBadge", "RuleBadge", "DirectBadge" };
            for (int i = 0; i < 3; i++) {
                var badge = Find<Border>(names[i]); badge.Background = PixelPet.Brush(mode == modes[i] ? "#65508E" : "#282532");
                ((TextBlock)badge.Child).Foreground = PixelPet.Brush(mode == modes[i] ? "#F0E8FF" : "#837C94");
            }
        }
        void Settings() {
            var dialog = new Window { Title = "Clash Pet · 设置", ShowInTaskbar = false, Width = 380, SizeToContent = SizeToContent.Height, Owner = window, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Background = PixelPet.Brush("#1D1E28"), Foreground = Brushes.White, FontFamily = window.FontFamily };
            dialog.Resources = window.Resources;
            var panel = new StackPanel { Margin = new Thickness(22) }; dialog.Content = panel;
            panel.Children.Add(new TextBlock { Text = "连接 Clash Verge", FontSize = 19, Margin = new Thickness(0, 0, 0, 15) });
            var automatic = new CheckBox { Content = "自动连接（推荐）", IsChecked = prefs.Address == "", Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 16) }; panel.Children.Add(automatic);
            var manual = new StackPanel { Visibility = prefs.Address == "" ? Visibility.Collapsed : Visibility.Visible }; panel.Children.Add(manual);
            automatic.Checked += (s, e) => manual.Visibility = Visibility.Collapsed;
            automatic.Unchecked += (s, e) => manual.Visibility = Visibility.Visible;
            manual.Children.Add(new TextBlock { Text = "本地 API 地址", FontSize = 11 });
            var address = new TextBox { Text = prefs.Address == "" ? "http://127.0.0.1:9090" : prefs.Address, Margin = new Thickness(0, 7, 0, 12), Padding = new Thickness(6) }; manual.Children.Add(address);
            manual.Children.Add(new TextBlock { Text = "API 密钥", FontSize = 11 });
            var secret = new PasswordBox { Margin = new Thickness(0, 7, 0, 12), Padding = new Thickness(6) }; manual.Children.Add(secret);
            try { if (prefs.Address != "") secret.Password = Connection(prefs).Secret; } catch { }
            panel.Children.Add(new TextBlock { Text = "观察策略组（留空自动选择）", FontSize = 11 });
            var groups = new ComboBox { IsEditable = true, Text = prefs.Group, Margin = new Thickness(0, 7, 0, 10), Padding = new Thickness(5) };
            foreach (string key in proxies.Keys.Where(k => k != "GLOBAL" && proxies[k] is Dictionary<string, object> && ((Dictionary<string, object>)proxies[k]).ContainsKey("all"))) groups.Items.Add(key);
            panel.Children.Add(groups);
            var hint = new TextBlock { Text = "只读取状态，不修改 Clash Verge 的代理设置。", Foreground = PixelPet.Brush("#AFA5C4"), FontSize = 11, TextWrapping = TextWrapping.Wrap }; panel.Children.Add(hint);
            var save = new Button { Content = "保存并连接", Margin = new Thickness(0, 15, 0, 0), Padding = new Thickness(9), IsDefault = true }; panel.Children.Add(save);
            save.Click += async (s, e) => {
                try {
                    string normalized = automatic.IsChecked == true ? "" : Endpoint.ValidateAddress(address.Text.Trim());
                    string encrypted = normalized == "" || secret.Password == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret.Password), null, DataProtectionScope.CurrentUser));
                    prefs.Address = normalized; prefs.ProtectedSecret = encrypted; prefs.Group = groups.Text.Trim(); generation++; Save(); dialog.Close(); await Refresh();
                } catch (Exception error) { hint.Text = error.Message; }
            };
            dialog.ShowDialog();
        }
        void Preview() {
            SetCompact(false);
            Find<Button>("CompactButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.Height != 144 || Find<Border>("Card").Visibility != Visibility.Collapsed) throw new Exception("Compact UI failed");
            Find<Button>("CompactButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.Height != 288 || Find<Border>("Card").Visibility != Visibility.Visible) throw new Exception("Expanded UI failed");
            if (window.FindName("CopyButton") != null || window.FindName("SettingsButton") != null || window.ContextMenu.Items.Count != 4) throw new Exception("Menu layout failed");
            mode = "rule"; Update(true, "在线 · 观察 节点选择", "日本 · Tokyo 01", 2482176, 98304);
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(window.Width, window.Height)); content.Arrange(new Rect(0, 0, window.Width, window.Height)); content.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create("preview.png")) encoder.Save(file);
        }
    }
}
