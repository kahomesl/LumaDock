using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LumaDock
{
    internal sealed partial class ControlCenter : Grid
    {
        static readonly Brush Tile = new SolidColorBrush(Color.FromArgb(68, 255, 255, 255));
        static readonly Brush Hover = new SolidColorBrush(Color.FromArgb(94, 255, 255, 255));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(38, 129, 245));
        static readonly FontFamily Symbols = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        readonly Action dismiss;
        readonly TextBlock time = Label("", 31), date = Label("", 13), network = Label("", 12);
        readonly TextBlock volume = Label("", 12), soundIcon = Icon("\uE767", 18);
        TextBlock percentage, device, muteIcon, outputNotice;
        Slider slider;
        Border level, knob;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Grid home = new Grid(), quick = new Grid(), outputs = new Grid();
        StackPanel rows;
        ScrollViewer devices;
        string pendingId;
        int verificationTicks;
        readonly Border globe = Badge(Icon("\uE774", 20));
        readonly System.Windows.Shapes.Path ring = new System.Windows.Shapes.Path { Stroke = Brushes.White, StrokeThickness = 2 };
        bool syncing, checkingNetwork;
        int ringValue = -1;

        public ControlCenter(List<Pin> pinned, Action<Pin> launch, Action dismiss)
        {
            this.dismiss = dismiss;
            Width = 320; Height = 254;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Children.Add(home);
            outputs.Visibility = quick.Visibility = Visibility.Collapsed;

            time.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            Place(home, time, 2, -4, 88, 44);
            Place(home, date, 94, 0, 143, 36);
            Place(home, Button(Ui.T("快速设置", "快速設定", "Quick Settings"), Icon("\uE9E9", 17), () => Page(true)), 242, 1, 34, 34);
            Place(home, Button(Ui.T("通知中心", "通知中心", "Notification Center"), Icon("\uEA8F", 16), () => Shortcut(0x4E)), 286, 1, 34, 34);

            Place(home, Card(null), 0, 46, 320, 60);
            Place(home, Button(Ui.T("选择 Wi-Fi 网络", "選擇 Wi-Fi 網路", "Choose a Wi-Fi network"), Info(globe, Ui.T("网络", "網路", "Network"), network), () => Wireless(true), true), 0, 46, 160, 60);
            Place(home, new Border { Background = Hover }, 160, 60, 1, 32);
            var sound = new Grid { Width = 36, Height = 36 };
            sound.Children.Add(Badge(soundIcon));
            sound.Children.Add(ring);
            Place(home, Button(Ui.T("调节音量", "調整音量", "Adjust volume"), Info(sound, Ui.T("音量", "音量", "Volume"), volume), () => Page(true), true), 161, 46, 159, 60);

            var apps = new UniformGrid { Rows = 3, Columns = 3, Margin = new Thickness(9, 7, 9, 7) };
            foreach (Pin pin in pinned)
            {
                if (apps.Children.Count == 9) break;
                var image = new Image { Source = Icons.Get(pin), Width = 23, Height = 23 };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                apps.Children.Add(Button(pin.Name, image, () => launch(pin), true));
            }
            var favorites = Card(apps);
            if (pinned.Count == 0)
            {
                var empty = Label(Ui.T("在应用库中\n右键固定应用", "在應用程式庫中\n按右鍵釘選應用程式", "Right-click an app\nin Apps to pin it here."), 13);
                empty.TextAlignment = TextAlignment.Center;
                favorites.Child = empty;
            }
            Place(home, favorites, 0, 116, 154, 138);
            Place(home, Button(Ui.T("键盘设置", "鍵盤設定", "Keyboard Settings"), Icon("\uE765"), () => Settings("easeofaccess-keyboard")), 166, 116, 71, 63);
            Place(home, Button(Ui.T("搜索", "搜尋", "Search"), Icon("\uE721"), () => Shortcut(0x53)), 249, 116, 71, 63);
            Place(home, Button(Ui.T("任务视图", "工作檢視", "Task View"), Icon("\uE7C4"), () => Shortcut(0x09)), 166, 191, 71, 63);
            Place(home, Button(Ui.T("显示设置", "顯示設定", "Display Settings"), Icon("\uE7F4"), () => Settings("display")), 249, 191, 71, 63);

            network.Text = volume.Text = "…";
            UpdateClock();
            timer.Tick += delegate { if (slider == null || !slider.IsMouseCaptureWithin) Refresh(); };
            Loaded += delegate {
                if (wirelessPanel != null) return;
                if (home.Visibility == Visibility.Visible) Refresh();
                timer.Start();
            };
            Unloaded += delegate { timer.Stop(); };
        }

        void BuildQuick()
        {
            Children.Add(quick);
            percentage = Label("", 13);
            device = Label("", 14);
            muteIcon = Icon("\uE767", 19);
            slider = new Slider { Minimum = 0, Maximum = 100, IsMoveToPointEnabled = true,
                IsSnapToTickEnabled = true, TickFrequency = 1, Height = 34, Opacity = 0 };
            level = new Border { Height = 5, Background = Accent, CornerRadius = new CornerRadius(3) };
            knob = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Brushes.White };
            Place(quick, Button(Ui.T("返回", "返回", "Back"), Icon("\uE76B", 15), () => Page(false)), 0, 0, 34, 34);
            var title = Label(Ui.T("快速设置", "快速設定", "Quick Settings"), 16);
            title.FontWeight = FontWeights.SemiBold;
            Place(quick, title, 46, 0, 180, 34);
            Place(quick, Button(Ui.T("刷新", "重新整理", "Refresh"), Icon("\uE72C", 16), Refresh), 286, 0, 34, 34);
            Place(quick, Button(Ui.T("选择 Wi-Fi 网络", "選擇 Wi-Fi 網路", "Choose a Wi-Fi network"), Info(Badge(Icon("\uE701", 20)), "Wi-Fi", Label(Ui.T("选择网络", "選擇網路", "Networks"), 12)),
                () => Wireless(true)), 0, 44, 155, 67);
            Place(quick, Button(Ui.T("选择蓝牙设备", "選擇藍牙裝置", "Choose a Bluetooth device"), Info(Badge(Icon("\uE702", 20)), Ui.T("蓝牙", "藍牙", "Bluetooth"), Label(Ui.T("选择设备", "選擇裝置", "Devices"), 12)),
                () => Wireless(false)), 165, 44, 155, 67);
            Place(quick, Card(null), 0, 122, 320, 56);
            Place(quick, Button(Ui.T("静音或取消静音", "靜音或取消靜音", "Mute or unmute"), muteIcon, ToggleMute, true), 6, 130, 40, 40);
            Place(quick, new Border { Background = Hover, CornerRadius = new CornerRadius(3) }, 58, 148, 204, 5);
            Place(quick, level, 58, 148, 0, 5);
            Place(quick, knob, 49, 141, 18, 18);
            Place(quick, slider, 49, 133, 222, 34);
            AutomationProperties.SetName(slider, Ui.T("系统音量", "系統音量", "System volume"));
            slider.ValueChanged += delegate {
                if (syncing) return;
                int value = (int)Math.Round(slider.Value);
                if (Audio.Use(ep => ep.SetMasterVolumeLevelScalar(value / 100f, IntPtr.Zero), null))
                    DrawVolume(value);
                else Refresh();
            };
            Place(quick, percentage, 275, 122, 44, 56);
            var output = new Grid();
            Place(output, Icon("\uE7F6", 19), 14, 0, 28, 65);
            Place(output, Label(Ui.T("音频输出", "音訊輸出", "Audio Output"), 12), 52, 11, 222, 20);
            Place(output, device, 52, 31, 222, 23);
            Place(output, Icon("\uE76C", 13), 278, 0, 28, 65);
            Place(quick, Button(Ui.T("选择声音输出设备", "選擇音訊輸出裝置", "Choose audio output"), output, ShowOutputs), 0, 189, 320, 65);
        }

        void BuildOutputs()
        {
            Children.Add(outputs);
            rows = new StackPanel();
            devices = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly };
            outputNotice = Label("", 12);
            Place(outputs, Button(Ui.T("返回快速设置", "返回快速設定", "Back to Quick Settings"), Icon("\uE76B", 15), () => Page(true)), 0, 0, 34, 34);
            var heading = Label(Ui.T("音频输出", "音訊輸出", "Audio Output"), 16);
            heading.FontWeight = FontWeights.SemiBold;
            Place(outputs, heading, 46, 0, 121, 34);
            var settings = Label(Ui.T("声音设置", "音效設定", "Sound Settings"), 13);
            settings.TextAlignment = TextAlignment.Center;
            Place(outputs, Button(Ui.T("打开系统声音设置", "開啟系統音效設定", "Open Sound Settings"), settings, () => Settings("sound"), true), 170, 0, 108, 34);
            Place(outputs, Button(Ui.T("刷新设备", "重新整理裝置", "Refresh devices"), Icon("\uE72C", 16), ShowOutputs), 286, 0, 34, 34);
            var bar = new Style(typeof(ScrollBar));
            bar.Setters.Add(new Setter(WidthProperty, 9.0));
            bar.Setters.Add(new Setter(MinWidthProperty, 9.0));
            bar.Setters.Add(new Setter(OpacityProperty, .35));
            bar.Setters.Add(new Setter(MarginProperty, new Thickness(6, 4, 0, 4)));
            devices.Resources.Add(typeof(ScrollBar), bar);
            devices.Content = rows;
            Place(outputs, devices, 0, 44, 320, 210);
            Place(outputs, outputNotice, 6, 230, 308, 24);
        }

        static DoubleAnimation Ease(double from, double to, int milliseconds)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) {
                FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
        }

        void EnterPage(FrameworkElement page, bool forward)
        {
            if (!IsLoaded || !SystemParameters.ClientAreaAnimation) return;
            var offset = new TranslateTransform();
            page.RenderTransform = offset;
            offset.BeginAnimation(TranslateTransform.XProperty, Ease(forward ? 14 : -14, 0, 175));
            page.BeginAnimation(OpacityProperty, Ease(.45, 1, 145));
        }

        FrameworkElement wirelessPanel;
        internal void Wireless(bool wifi)
        {
            bool quickPage=quick.Visibility==Visibility.Visible;
            timer.Stop();
            home.Visibility=quick.Visibility=outputs.Visibility=Visibility.Collapsed;
            Action back=delegate {
                Children.Remove(wirelessPanel);
                wirelessPanel=null;
                Page(quickPage);
                if(IsLoaded)timer.Start();
            };
            wirelessPanel=wifi ? (FrameworkElement)new WifiPanel(back) : new BluetoothPanel(back);
            Children.Add(wirelessPanel);
            EnterPage(wirelessPanel, true);
        }

        internal void Page(bool more)
        {
            var destination = more ? quick : home;
            bool entering = destination.Visibility != Visibility.Visible;
            bool forward = more && home.Visibility == Visibility.Visible;
            if (more && slider == null) BuildQuick();
            outputs.Visibility = Visibility.Collapsed;
            home.Visibility = more ? Visibility.Collapsed : Visibility.Visible;
            quick.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
            Refresh();
            if (entering) EnterPage(destination, forward);
            if (more && slider.IsEnabled) slider.Focus();
        }

        void UpdateClock()
        {
            var now = DateTime.Now;
            time.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            date.Text = now.ToString(Ui.T("M月d日  dddd", "M月d日  dddd", "ddd, MMM d"), Ui.Culture);
        }

        async void UpdateNetwork()
        {
            if (checkingNetwork || !home.IsVisible) return;
            checkingNetwork = true;
            bool? connected = null;
            try { connected = await Task.Run(() => NetworkInterface.GetIsNetworkAvailable()); }
            catch (System.ComponentModel.Win32Exception) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            finally { checkingNetwork = false; }
            if (!home.IsVisible) return;
            globe.Background = connected == true ? Accent : Tile;
            network.Text = !connected.HasValue ? Ui.T("状态未知", "狀態不明", "Unknown") : connected.Value ? Ui.T("已连接", "已連線", "Connected") : Ui.T("未连接", "未連線", "Disconnected");
        }

        void Refresh()
        {
            if (wirelessPanel != null) return;
            if (outputs.Visibility == Visibility.Visible) { RefreshOutputs(); return; }
            bool onHome = home.Visibility == Visibility.Visible;
            if (onHome) { UpdateClock(); UpdateNetwork(); }
            else device.Text = Ui.T("选择输出设备", "選擇輸出裝置", "Choose a device");
            int value = 0;
            bool muted = false;
            bool ok = Audio.Use(ep => {
                float scalar;
                ep.GetMasterVolumeLevelScalar(out scalar);
                ep.GetMute(out muted);
                value = (int)Math.Round(scalar * 100);
            }, onHome ? null : (Action<string>)(s => device.Text = s));
            if (onHome)
            {
                soundIcon.Text = muted || !ok ? "\uE74F" : "\uE767";
                volume.Text = !ok ? Ui.T("无设备", "無裝置", "No device") : muted ? Ui.T("已静音", "已靜音", "Muted") : value + "%";
                DrawRing(value);
                return;
            }
            syncing = true;
            try { slider.IsEnabled = ok; slider.Value = value; }
            finally { syncing = false; }
            knob.Visibility = ok ? Visibility.Visible : Visibility.Hidden;
            muteIcon.Text = muted || !ok ? "\uE74F" : "\uE767";
            DrawVolume(value);
            if (!ok) percentage.Text = "—";
        }

        internal sealed class Output
        {
            internal string Id, Name;
            internal bool Current, Console;
        }

        void ShowOutputs()
        {
            bool entering = outputs.Visibility != Visibility.Visible;
            if (devices == null) BuildOutputs();
            home.Visibility = quick.Visibility = Visibility.Collapsed;
            outputs.Visibility = Visibility.Visible;
            pendingId = null;
            outputNotice.Text = "";
            RefreshOutputs();
            if (entering) EnterPage(outputs, true);
        }

        void ChooseOutput(Output item)
        {
            pendingId = item.Id;
            verificationTicks = (item.Current && item.Console) || Audio.Select(item.Id) ? 2 : 0;
            RefreshOutputs();
        }

        void RefreshOutputs()
        {
            var list = Audio.PlaybackDevices();
            if (list == null || list.Count == 0)
            {
                rows.Children.Clear();
                outputNotice.Text = list == null ?
                    Ui.T("读取设备失败，请刷新或打开声音设置。", "無法讀取裝置，請重新整理或開啟音效設定。", "Can't list devices. Refresh or open Sound Settings.") :
                    Ui.T("没有可用的播放设备，请连接后刷新。", "找不到播放裝置，請連接後重新整理。", "Connect an audio device, then refresh.");
            }
            else
            {
                if (pendingId != null)
                {
                    bool confirmed = list.Exists(d => d.Id == pendingId && d.Current && d.Console);
                    outputNotice.Text = confirmed ? "" : verificationTicks > 0 ? Ui.T("正在切换…", "正在切換…", "Switching…") :
                        Ui.T("未能确认切换，请在声音设置中检查。", "無法確認切換結果，請檢查音效設定。", "Can't verify output. Check Sound Settings.");
                    if (confirmed || verificationTicks-- <= 0) pendingId = null;
                }
                else if (rows.Children.Count == 0) outputNotice.Text = "";
                DrawOutputs(list);
            }
            devices.Height = outputNotice.Text.Length == 0 ? 210 : 184;
        }

        void DrawOutputs(List<Output> list)
        {
            // Keep keyboard focus and scroll position during periodic refreshes.
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (i < rows.Children.Count)
                {
                    var old = (Output)((Button)rows.Children[i]).Tag;
                    if (old.Id == item.Id && old.Name == item.Name && old.Current == item.Current && old.Console == item.Console) continue;
                    rows.Children.RemoveAt(i);
                }
                var row = new Grid();
                var badge = Badge(Icon("\uE767", 16));
                if (item.Current) badge.Background = Accent;
                Place(row, badge, 10, 8, 31, 31);
                var name = Label(item.Name, 13);
                name.Margin = new Thickness(51, 0, 38, 0);
                row.Children.Add(name);
                if (item.Current)
                {
                    var check = Icon("\uE73E", 17);
                    check.HorizontalAlignment = HorizontalAlignment.Right;
                    check.Margin = new Thickness(0, 0, 14, 0);
                    row.Children.Add(check);
                }
                var button = Button(item.Current ? Ui.F("{0} · 当前输出", "{0} · 目前輸出", "{0} · Current output", item.Name) : item.Name, row, () => ChooseOutput(item));
                button.Tag = item;
                button.Height = 47;
                button.Margin = new Thickness(0, 0, 0, 6);
                rows.Children.Insert(i, button);
            }
            if (rows.Children.Count > list.Count) rows.Children.RemoveRange(list.Count, rows.Children.Count - list.Count);
        }

        void DrawVolume(int value)
        {
            level.Width = value * 2.04;
            knob.Margin = new Thickness(49 + level.Width, 141, 0, 0);
            percentage.Text = value + "%";
        }

        void DrawRing(int value)
        {
            if (ringValue == value) return;
            ringValue = value;
            double angle = Math.Min(value, 99.99) * Math.PI / 50;
            var arc = new StreamGeometry();
            using (var pen = arc.Open())
            {
                pen.BeginFigure(new Point(18, 1), false, false);
                pen.ArcTo(new Point(18 + 17 * Math.Sin(angle), 18 - 17 * Math.Cos(angle)),
                    new Size(17, 17), 0, angle > Math.PI, SweepDirection.Clockwise, true, false);
            }
            ring.Data = arc;
        }

        void ToggleMute()
        {
            Audio.Use(ep => { bool muted; ep.GetMute(out muted); ep.SetMute(!muted, IntPtr.Zero); }, null);
            Refresh();
        }

        void Settings(string page)
        {
            dismiss();
            try { Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { MessageBox.Show(Ui.T("无法打开 Windows 设置。", "無法開啟 Windows 設定。", "Can't open Windows settings."), "LumaDock"); }
        }

        void Shortcut(byte key) { dismiss(); WinKey(key); }

        [DllImport("user32.dll")]
        static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr info);

        internal static void WinKey(byte key)
        {
            keybd_event(0x5B, 0, 1, UIntPtr.Zero);
            if (key != 0)
            {
                keybd_event(key, 0, 0, UIntPtr.Zero);
                keybd_event(key, 0, 2, UIntPtr.Zero);
            }
            keybd_event(0x5B, 0, 3, UIntPtr.Zero);
        }

        internal static int OutputVolume()
        {
            int level=-1;
            Audio.Use(ep=>{
                float value;
                bool muted;
                ep.GetMasterVolumeLevelScalar(out value);
                ep.GetMute(out muted);
                level=muted?0:(int)Math.Round(value*100);
            },null);
            return level;
        }

        internal static void Place(Grid parent, FrameworkElement child, double x, double y, double w, double h)
        {
            child.HorizontalAlignment = HorizontalAlignment.Left;
            child.VerticalAlignment = VerticalAlignment.Top;
            child.Margin = new Thickness(x, y, 0, 0);
            child.Width = w; child.Height = h;
            if (child is TextBlock)
                ((TextBlock)child).Padding = new Thickness(0, Math.Max(0, (h - ((TextBlock)child).FontSize * 1.35) / 2), 0, 0);
            parent.Children.Add(child);
        }

        internal static TextBlock Label(string text, double size)
        {
            return new TextBlock { Text = text, FontFamily = Ui.Font, FontSize = size,
                Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        internal static TextBlock Icon(string code, double size = 21)
        {
            return new TextBlock { Text = code, FontFamily = Symbols, FontSize = size, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
        }

        internal static Border Card(UIElement content)
        {
            return new Border { CornerRadius = new CornerRadius(17), Background = Tile, Child = content };
        }

        internal static Border Badge(UIElement content)
        {
            var badge = Card(content);
            badge.Width = badge.Height = 36;
            badge.Background = new SolidColorBrush(Color.FromArgb(39, 255, 255, 255));
            return badge;
        }

        static StackPanel Info(UIElement badge, string name, TextBlock status)
        {
            status.Opacity = .85;
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            text.Children.Add(Label(name, 14));
            text.Children.Add(status);
            var info = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0) };
            info.Children.Add(badge);
            info.Children.Add(text);
            return info;
        }

        sealed class PressButton : Button
        {
            protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
            {
                base.OnIsPressedChanged(e);
                var face = (Border)Content;
                if (!IsVisible || !SystemParameters.ClientAreaAnimation)
                {
                    face.RenderTransform = Transform.Identity;
                    return;
                }
                var scale = face.RenderTransform as ScaleTransform;
                if (scale == null)
                {
                    face.RenderTransformOrigin = new Point(.5, .5);
                    face.RenderTransform = scale = new ScaleTransform();
                }
                double from = scale.ScaleX;
                double to = IsPressed ? 1 - Math.Min(.06, 4 / Math.Max(1, ActualWidth)) : 1;
                scale.ScaleX = scale.ScaleY = to;
                var animation = Ease(from, to, IsPressed ? 65 : 135);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
            }
        }

        static readonly ControlTemplate ButtonTemplate = new ControlTemplate(typeof(Button)) {
            VisualTree = new FrameworkElementFactory(typeof(ContentPresenter))
        };

        internal static Button Button(string name, UIElement content, Action action, bool clear = false)
        {
            var face = Card(content);
            if (clear) face.Background = Brushes.Transparent;
            Brush rest = face.Background;
            var button = new PressButton { Content = face, Cursor = Cursors.Hand, ToolTip = name, Template = ButtonTemplate };
            AutomationProperties.SetName(button, name);
            button.MouseEnter += delegate { face.Background = clear ? Tile : Hover; };
            button.MouseLeave += delegate { face.Background = rest; };
            button.Click += delegate { action(); };
            return button;
        }

        // Resolve the current default endpoint on every action so unplugging a headset
        // never leaves a stale COM object behind. Refresh only uses the read methods.
        internal static partial class Audio
        {
            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
            class Enumerator { }
            [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IDevices
            {
                void EnumAudioEndpoints(int flow, uint state, out IDeviceCollection endpoints);
                void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
            }
            [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IDeviceCollection
            {
                void GetCount(out uint count);
                void Item(uint index, out IDevice device);
            }
            [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IDevice
            {
                void Activate(ref Guid iid, int clsctx, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object service);
                void OpenPropertyStore(int access, out IProperties properties);
                void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            }
            // Undocumented on Windows 11. Never change the communications role.
            [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
            class PolicyClient { }
            [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IPolicyConfig
            {
                void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat();
                void GetProcessingPeriod(); void SetProcessingPeriod(); void GetShareMode(); void SetShareMode();
                void GetPropertyValue(); void SetPropertyValue();
                [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
            }
            [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            internal interface IVolume
            {
                void RegisterControlChangeNotify(); void UnregisterControlChangeNotify(); void GetChannelCount();
                void SetMasterVolumeLevel();
                void SetMasterVolumeLevelScalar(float value, IntPtr context);
                void GetMasterVolumeLevel();
                void GetMasterVolumeLevelScalar(out float value);
                void SetChannelVolumeLevel(); void SetChannelVolumeLevelScalar(); void GetChannelVolumeLevel(); void GetChannelVolumeLevelScalar();
                void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
                void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
            }
            [StructLayout(LayoutKind.Sequential)]
            struct PropertyKey { public Guid Format; public int Id; }
            [StructLayout(LayoutKind.Explicit, Size = 24)]
            struct Variant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public IntPtr String; }
            [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IProperties
            {
                void GetCount(); void GetAt();
                void GetValue(ref PropertyKey key, out Variant variant);
            }
            [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);

            static string FriendlyName(IDevice device)
            {
                IProperties properties = null;
                try
                {
                    var key = new PropertyKey { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
                    device.OpenPropertyStore(0, out properties);
                    Variant value;
                    properties.GetValue(ref key, out value);
                    try { return value.Type == 31 ? Marshal.PtrToStringUni(value.String) : null; }
                    finally { PropVariantClear(ref value); }
                }
                catch (COMException) { return null; }
                finally { if (properties != null) Marshal.ReleaseComObject(properties); }
            }

            static string DefaultId(IDevices devices, int role)
            {
                IDevice endpoint = null;
                try
                {
                    devices.GetDefaultAudioEndpoint(0, role, out endpoint);
                    string id;
                    endpoint.GetId(out id);
                    return id;
                }
                catch (COMException) { return null; }
                finally { if (endpoint != null) Marshal.ReleaseComObject(endpoint); }
            }

            internal static List<Output> PlaybackDevices()
            {
                IDevices devices = null;
                IDeviceCollection endpoints = null;
                try
                {
                    devices = (IDevices)new Enumerator();
                    devices.EnumAudioEndpoints(0, 1, out endpoints); // eRender, DEVICE_STATE_ACTIVE
                    uint count;
                    endpoints.GetCount(out count);
                    string current = DefaultId(devices, 1), console = DefaultId(devices, 0);
                    var list = new List<Output>();
                    for (uint i = 0; i < count; i++)
                    {
                        IDevice endpoint = null;
                        try
                        {
                            endpoints.Item(i, out endpoint);
                            string id;
                            endpoint.GetId(out id);
                            if (String.IsNullOrEmpty(id)) continue;
                            string name = FriendlyName(endpoint);
                            list.Add(new Output { Id = id, Current = id == current, Console = id == console,
                                Name = String.IsNullOrWhiteSpace(name) ? Ui.F("播放设备 {0}", "播放裝置 {0}", "Playback device {0}", i + 1) : name });
                        }
                        catch (COMException) { } // A device may disappear between enumeration and lookup.
                        finally { if (endpoint != null) Marshal.ReleaseComObject(endpoint); }
                    }
                    return list;
                }
                catch (COMException) { return null; }
                catch (UnauthorizedAccessException) { return null; }
                finally
                {
                    if (endpoints != null) Marshal.ReleaseComObject(endpoints);
                    if (devices != null) Marshal.ReleaseComObject(devices);
                }
            }

            internal static bool Select(string id)
            {
                IPolicyConfig policy = null;
                try
                {
                    policy = (IPolicyConfig)new PolicyClient();
                    return policy.SetDefaultEndpoint(id, 0) >= 0 && policy.SetDefaultEndpoint(id, 1) >= 0;
                }
                catch (InvalidCastException) { return false; }
                catch (COMException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
                finally { if (policy != null) Marshal.ReleaseComObject(policy); }
            }

            internal static bool Use(Action<IVolume> action, Action<string> readName)
            {
                IDevices devices = null;
                IDevice device = null;
                object volume = null;
                try
                {
                    devices = (IDevices)new Enumerator();
                    devices.GetDefaultAudioEndpoint(0, 1, out device);
                    Guid iid = typeof(IVolume).GUID;
                    device.Activate(ref iid, 23, IntPtr.Zero, out volume);
                    action((IVolume)volume);
                    if (readName != null) readName(FriendlyName(device) ?? Ui.T("选择输出设备", "選擇輸出裝置", "Choose a device"));
                    return true;
                }
                catch (COMException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
                finally
                {
                    if (volume != null) Marshal.ReleaseComObject(volume);
                    if (device != null) Marshal.ReleaseComObject(device);
                    if (devices != null) Marshal.ReleaseComObject(devices);
                }
            }
        }
    }
}

