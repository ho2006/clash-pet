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

namespace ClashPet {
    // Original vector pixel art: cat ears and violet palette, with a compact robot silhouette.
    public sealed class PixelPet : FrameworkElement {
        public int Frame;
        public bool Online;
        static readonly string[] Sprite = {
            "    oo                oo    ",
            "    oao              oao    ",
            "    oaao            oaao    ",
            "    oabbaooooooooooabbao    ",
            "    oabbbaaaaaaaaaabbbao    ",
            "   oaaabbbbbbbbbbbbaaaao    ",
            "  oaaaabccccccccccbaaaaao   ",
            "  oaabccccccccccccccbaao   ",
            "  oabccccccccccccccccbao   ",
            "  oabcccoooccccooocccbao   ",
            "  oabcccoooccccooocccbao   ",
            "  oabcccoooccccooocccbao   ",
            "  oabccccccccccccccccbao   ",
            "  oabccddccccccccddccbao   ",
            "  oabccccccooccccccccbao   ",
            "  oaabccccccccccccccbaao   ",
            "   oaaabbbbbbbbbbbbaaao    ",
            "   oaaaaaaeeeeeaaaaaaao    ",
            "  oaoaaaaaefffeaaaaaoao    ",
            "  oaoaaaaaefffeaaaaaoao    ",
            "   ooaaaaaeeeeeaaaaaoo     ",
            "    oaaaaaaaaaaaaaao      ",
            "     oooooooooooooo       ",
            "      oooo    oooo        ",
            "     oaaao    oaaao       ",
            "     ooooo    ooooo       "
        };
        static readonly Dictionary<char, Brush> Palette = new Dictionary<char, Brush> {
            {'o', Brush("#32284A")}, {'a', Brush("#8870CF")}, {'b', Brush("#C5B5F0")},
            {'c', Brush("#EEE9FC")}, {'d', Brush("#C9A0DD")}, {'e', Brush("#50416F")}, {'f', Brush("#95F0D0")}
        };
        internal static Brush Brush(string hex) { var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); brush.Freeze(); return brush; }
        protected override void OnRender(DrawingContext dc) {
            double x = Math.Round((ActualWidth - 112) / 2), y = 17 + (Frame % 16 < 8 ? 0 : -4);
            dc.DrawEllipse(Brush("#28222F"), null, new Point(ActualWidth / 2, 139), 39, 5);
            bool blink = Frame % 40 >= 37;
            for (int row = 0; row < Sprite.Length; row++) for (int col = 0; col < Sprite[row].Length; col++) {
                char pixel = Sprite[row][col]; if (pixel == ' ') continue;
                if (blink && row >= 9 && row <= 10 && pixel == 'o' && col > 6 && col < 20) pixel = 'c';
                Brush brush = pixel == 'f' && !Online ? Brush("#DDAA78") : Palette[pixel];
                dc.DrawRectangle(brush, null, new Rect(x + col * 4, y + row * 4, 4, 4));
            }
            var star = Brush(Online ? "#A68CE6" : "#70677F");
            int sway = Frame % 16 < 8 ? 3 : 0;
            dc.DrawRectangle(star, null, new Rect(x - 19, 45 + sway, 4, 12));
            dc.DrawRectangle(star, null, new Rect(x - 23, 49 + sway, 12, 4));
            dc.DrawRectangle(star, null, new Rect(x + 125, 79 - sway, 4, 4));
            dc.DrawRectangle(Brush("#B8A5E8"), null, new Rect(x + 110, 25, 4, 4));
        }
    }

    public sealed class Preferences {
        public string Address = "";
        public string ProtectedSecret = "";
        public string Group = "";
        public double Left = -1, Top = -1;
        public bool Topmost = true;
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
        static readonly string PrefPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClashPet", "settings.json");
        T Find<T>(string name) where T : class { return window.FindName(name) as T; }

        [STAThread]
        public static int Main(string[] args) {
            try {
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
            try { if (File.Exists(PrefPath)) prefs = new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(PrefPath)) ?? new Preferences(); } catch { prefs = new Preferences(); }
            var area = SystemParameters.WorkArea;
            window.Left = prefs.Left < 0 ? area.Right - window.Width - 28 : Math.Max(area.Left, Math.Min(prefs.Left, area.Right - window.Width));
            window.Top = prefs.Top < 0 ? area.Bottom - window.Height - 22 : Math.Max(area.Top, Math.Min(prefs.Top, area.Bottom - window.Height));
            window.Topmost = prefs.Topmost;
            Find<Grid>("PetHost").Children.Add(pet);
            Find<Grid>("PetHost").MouseLeftButtonDown += (s, e) => {
                if (e.ClickCount == 2) Find<Border>("Card").Visibility = Find<Border>("Card").Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible;
                else window.DragMove();
            };
            Find<Button>("SettingsButton").Click += (s, e) => Settings();
            window.KeyDown += (s, e) => { if (e.Key == Key.Escape) window.Close(); if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control) Settings(); };
            var menu = new ContextMenu();
            var settings = new MenuItem { Header = "连接与策略组…" }; settings.Click += (s, e) => Settings(); menu.Items.Add(settings);
            var top = new MenuItem { Header = "始终置顶", IsCheckable = true, IsChecked = prefs.Topmost }; top.Click += (s, e) => { window.Topmost = top.IsChecked; prefs.Topmost = top.IsChecked; Save(); }; menu.Items.Add(top);
            var quit = new MenuItem { Header = "退出宠物" }; quit.Click += (s, e) => window.Close(); menu.Items.Add(quit); window.ContextMenu = menu;
            refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; refresh.Tick += async (s, e) => await Refresh();
            animation = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) }; animation.Tick += (s, e) => { pet.Frame++; pet.InvalidateVisual(); };
            window.Loaded += async (s, e) => { animation.Start(); refresh.Start(); await Refresh(); };
            window.Closed += (s, e) => { closed = true; refresh.Stop(); animation.Stop(); prefs.Left = window.Left; prefs.Top = window.Top; Save(); };
        }
        void Save() {
            try { Directory.CreateDirectory(Path.GetDirectoryName(PrefPath)); File.WriteAllText(PrefPath, new JavaScriptSerializer().Serialize(prefs)); }
            catch { Find<TextBlock>("Status").Text = "设置保存失败"; }
        }
        Endpoint Connection() {
            if (prefs.Address == "") return Endpoint.Discover();
            string secret = prefs.ProtectedSecret == "" ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(prefs.ProtectedSecret), null, DataProtectionScope.CurrentUser));
            return new Endpoint { Address = Endpoint.ValidateAddress(prefs.Address), Secret = secret };
        }
        async Task Refresh() {
            if (busy || closed) return;
            busy = true; int current = generation;
            try {
                var endpoint = Connection();
                var configTask = Api.Get(endpoint, "/configs");
                var proxiesTask = Api.Get(endpoint, "/proxies");
                var trafficTask = Api.Get(endpoint, "/traffic");
                await Task.WhenAll(configTask, proxiesTask, trafficTask);
                if (closed || current != generation) return;
                mode = Api.Str(configTask.Result, "mode").ToLowerInvariant();
                proxies = (Dictionary<string, object>)proxiesTask.Result["proxies"];
                string group = mode == "global" ? "GLOBAL" : prefs.Group;
                // ponytail: observe one group in rule mode; per-connection routing belongs in a separate inspector.
                if (mode == "rule" && group == "") group = proxies.Keys.FirstOrDefault(k => k != "GLOBAL" && proxies[k] is Dictionary<string, object> && ((Dictionary<string, object>)proxies[k]).ContainsKey("all")) ?? "";
                string node = mode == "direct" ? "DIRECT · 直连" : group == "" ? "未发现策略组" : !proxies.ContainsKey(group) ? "策略组不存在 · 请重新选择" : Api.Resolve(proxies, group);
                string status = mode == "rule" ? "在线 · 观察 " + (group == "" ? "未选择" : group) : "在线 · Clash Verge";
                Update(true, status, node, Convert.ToDouble(trafficTask.Result["down"]), Convert.ToDouble(trafficTask.Result["up"]));
                Find<TextBlock>("Status").ToolTip = status + (mode == "rule" ? "\n规则可能分流到不同节点；此处仅显示所选策略组。" : "\n内核在线不代表系统代理或 TUN 已开启。");
            } catch (Exception error) {
                if (!closed && current == generation) {
                    mode = ""; Update(false, "离线 · 等待 Clash Verge", "尚未连接", 0, 0);
                    Find<TextBlock>("Status").ToolTip = "请启动 Clash Verge，或通过 ··· 设置本地 API。\n" + error.GetType().Name;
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
            var dialog = new Window { Title = "Clash Pet · 设置", Width = 380, Height = 380, Owner = window, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Background = PixelPet.Brush("#201E2B"), Foreground = Brushes.White, FontFamily = window.FontFamily };
            var panel = new StackPanel { Margin = new Thickness(22) }; dialog.Content = panel;
            panel.Children.Add(new TextBlock { Text = "连接 Clash Verge", FontSize = 19, Margin = new Thickness(0, 0, 0, 15) });
            panel.Children.Add(new TextBlock { Text = "API 地址（留空自动读取 Clash Verge 配置）", FontSize = 11 });
            var address = new TextBox { Text = prefs.Address, Margin = new Thickness(0, 7, 0, 12), Padding = new Thickness(6) }; panel.Children.Add(address);
            panel.Children.Add(new TextBlock { Text = "API 密钥（自动连接时无需填写）", FontSize = 11 });
            var secret = new PasswordBox { Margin = new Thickness(0, 7, 0, 12), Padding = new Thickness(6) }; panel.Children.Add(secret);
            try { if (prefs.Address != "") secret.Password = Connection().Secret; } catch { }
            panel.Children.Add(new TextBlock { Text = "规则模式观察的策略组", FontSize = 11 });
            var groups = new ComboBox { IsEditable = true, Text = prefs.Group, Margin = new Thickness(0, 7, 0, 10), Padding = new Thickness(5) };
            foreach (string key in proxies.Keys.Where(k => k != "GLOBAL" && proxies[k] is Dictionary<string, object> && ((Dictionary<string, object>)proxies[k]).ContainsKey("all"))) groups.Items.Add(key);
            panel.Children.Add(groups);
            var hint = new TextBlock { Text = "只读取状态，不修改 Clash Verge 的代理设置。", Foreground = PixelPet.Brush("#AFA5C4"), FontSize = 11, TextWrapping = TextWrapping.Wrap }; panel.Children.Add(hint);
            var save = new Button { Content = "保存并连接", Margin = new Thickness(0, 15, 0, 0), Padding = new Thickness(9), IsDefault = true }; panel.Children.Add(save);
            save.Click += async (s, e) => {
                try {
                    string normalized = address.Text.Trim() == "" ? "" : Endpoint.ValidateAddress(address.Text.Trim());
                    string encrypted = normalized == "" || secret.Password == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret.Password), null, DataProtectionScope.CurrentUser));
                    prefs.Address = normalized; prefs.ProtectedSecret = encrypted; prefs.Group = groups.Text.Trim(); generation++; Save(); dialog.Close(); await Refresh();
                } catch (Exception error) { hint.Text = error.Message; }
            };
            dialog.ShowDialog();
        }
        void Preview() {
            mode = "rule"; Update(true, "在线 · 观察 节点选择", "日本 · Tokyo 01", 2482176, 98304);
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(294, 318)); content.Arrange(new Rect(0, 0, 294, 318)); content.UpdateLayout();
            var bitmap = new RenderTargetBitmap(294, 318, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create("preview.png")) encoder.Save(file);
        }
    }
}
