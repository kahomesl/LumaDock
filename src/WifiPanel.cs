using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using C = LumaDock.ControlCenter;

namespace LumaDock
{
    internal sealed class WifiPanel : Grid
    {
        readonly Grid body = new Grid();
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(38, 129, 245));
        readonly Button refresh;
        readonly Action back;
        List<Network> networks;
        PasswordBox password;
        CancellationTokenSource pending;
        bool detail, hasAccess;

        public WifiPanel(Action back)
        {
            this.back = back;
            Width = 320; Height = 254;
            C.Place(this, C.Button(Ui.T("返回", "返回", "Back"), C.Icon("\uE76B", 15), Back), 0, 0, 34, 34);
            var title = C.Label("Wi-Fi", 16);
            title.FontWeight = FontWeights.SemiBold;
            C.Place(this, title, 46, 0, 144, 34);
            C.Place(this, C.Radio(true, () => Load(false)), 196, 0, 80, 34);
            refresh = C.Button(Ui.T("刷新网络", "重新整理網路", "Refresh networks"), C.Icon("\uE72C", 16), () => Load(true));
            C.Place(this, refresh, 286, 0, 34, 34);
            C.Place(this, body, 0, 44, 320, 210);
            IsVisibleChanged += delegate {
                if (IsVisible) Load(false);
                else Stop();
            };
            Unloaded += delegate { Stop(); };
        }

        void Back()
        {
            if (detail && networks != null) ShowList();
            else { Stop(); back(); }
        }

        void Stop()
        {
            if (pending != null) pending.Cancel();
            pending = null;
            networks = null;
            Reset();
        }

        void Reset()
        {
            if (password != null) password.Clear();
            password = null;
            detail = false;
            body.Children.Clear();
        }

        void Notice(string text, bool retry)
        {
            Reset();
            var label = C.Label(text, 13);
            label.TextAlignment = TextAlignment.Center;
            label.TextWrapping = TextWrapping.Wrap;
            label.Margin = new Thickness(15, 0, 15, retry ? 55 : 0);
            body.Children.Add(label);
            if (retry) C.Place(body, ActionButton(Ui.T("重试", "重試", "Retry"), () => Load(true)), 103, 140, 114, 35);
        }

        static Button ActionButton(string text, Action action)
        {
            var label = C.Label(text, 13);
            label.TextAlignment = TextAlignment.Center;
            return C.Button(text, label, action);
        }

        async void Load(bool scan, Network target = null, SecureString key = null)
        {
            if (!IsVisible) { if (key != null) key.Dispose(); return; }
            Stop();
            var request = pending = new CancellationTokenSource();
            refresh.IsEnabled = false;
            refresh.Opacity = .45;
            Notice(target == null ? Ui.T("正在查找无线网络…", "正在搜尋 Wi-Fi 網路…", "Searching for Wi-Fi networks…") :
                target.Current ? Ui.T("正在断开…", "正在中斷連線…", "Disconnecting…") :
                Ui.T("正在连接…", "正在連線…", "Connecting…"), false);
            try
            {
                // On Windows 11 the first available-network query may display a location prompt.
                bool first = !hasAccess && target == null;
                List<Network> result;
                using (first ? DeviceAsync.KeepOpen(this) : null)
                    result = await Task.Run(() => Query(scan && !first, target, key, request.Token));
                if (request.IsCancellationRequested) return;
                hasAccess = true;
                networks = result;
                ShowList();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!request.IsCancellationRequested)
                    Notice(ex is WifiError ? ex.Message : Ui.T("无法访问无线网络服务，请稍后重试。", "無法存取無線網路服務，請稍後再試。", "Wi-Fi is unavailable. Try again later."), true);
            }
            finally
            {
                if (key != null) key.Dispose();
                if (request == pending)
                {
                    pending = null;
                    refresh.IsEnabled = true;
                    refresh.Opacity = 1;
                }
                request.Dispose();
            }
        }

        void ShowList()
        {
            Reset();
            if (networks.Count == 0) { Notice(Ui.T("没有发现可用的无线网络。", "找不到可用的 Wi-Fi 網路。", "No Wi-Fi networks found."), true); return; }
            var rows = new StackPanel();
            foreach (var n in networks.OrderByDescending(x => x.Current).ThenByDescending(x => x.Raw.Signal))
            {
                var row = new Grid();
                var badge = C.Badge(C.Icon("\uE701", 16));
                if (n.Current) badge.Background = Accent;
                C.Place(row, badge, 10, 8, 31, 31);
                var text = new StackPanel { Margin = new Thickness(51, 0, 35, 0), VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(C.Label(n.Name, 13));
                var sub = C.Label(n.Info, 11);
                sub.Opacity = .83;
                text.Children.Add(sub);
                row.Children.Add(text);
                var arrow = C.Icon(n.Current ? "\uE73E" : "\uE76C", n.Current ? 17 : 12);
                arrow.Margin = new Thickness(0, 0, 14, 0);
                arrow.HorizontalAlignment = HorizontalAlignment.Right;
                row.Children.Add(arrow);
                var button = C.Button(n.Name + " · " + n.Info, row, () => Choose(n));
                button.Height = 47;
                button.Margin = new Thickness(0, 0, 0, 5);
                rows.Children.Add(button);
            }
            var list = new ScrollViewer { Content = rows, Height = 208, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly };
            var bar = new Style(typeof(ScrollBar));
            bar.Setters.Add(new Setter(WidthProperty, 9d));
            bar.Setters.Add(new Setter(MinWidthProperty, 9d));
            bar.Setters.Add(new Setter(OpacityProperty, .35));
            bar.Setters.Add(new Setter(MarginProperty, new Thickness(6, 4, 0, 4)));
            list.Resources.Add(typeof(ScrollBar), bar);
            body.Children.Add(list);
        }

        void Choose(Network n)
        {
            Reset();
            detail = true;
            var grid = new Grid();
            body.Children.Add(C.Card(grid));
            var name = C.Label(n.Name, 15);
            name.FontWeight = FontWeights.SemiBold;
            C.Place(grid, name, 16, 10, 288, 28);
            C.Place(grid, C.Label(n.Info, 12), 16, 38, 288, 21);
            string issue = n.Blocked;
            bool needsKey = !n.Current && !n.Saved && !n.Open && issue == null;
            var text = C.Label(issue ?? (n.Current ? Ui.T("要断开当前 Wi-Fi 连接吗？", "要中斷目前的 Wi-Fi 連線嗎？", "Disconnect from this Wi-Fi network?") :
                n.Open ? Ui.T("此网络未加密，请确认来源可信。", "此網路未加密，請確認來源可信。", "This network is open. Only connect if you trust it.") :
                needsKey ? Ui.T("输入网络密码，仅用于本次连接。", "輸入網路密碼，僅供本次連線使用。", "Enter the password for this connection only.") :
                Ui.T("使用 Windows 已保存的网络配置。", "使用 Windows 儲存的網路設定。", "Use the network profile saved in Windows.")), 13);
            text.TextWrapping = TextWrapping.Wrap;
            text.Margin = new Thickness(16, 60, 16, needsKey ? 112 : 54);
            grid.Children.Add(text);
            C.Place(grid, ActionButton(issue == null ? Ui.T("取消", "取消", "Cancel") : Ui.T("返回列表", "返回清單", "Back to networks"), ShowList), 16, 157, issue == null ? 138 : 288, 37);
            if (issue != null) return;
            Action submit = delegate {
                if (!detail) return;
                SecureString key = needsKey ? password.SecurePassword : null;
                if (needsKey && (key.Length < 8 || (key.Length > 63 && n.Raw.Auth != 7)))
                {
                    key.Dispose();
                    text.Text = Ui.T("请输入 8 至 63 位网络密码。", "請輸入 8 至 63 個字元的網路密碼。", "Enter a password of 8 to 63 characters.");
                    return;
                }
                Load(false, n, key);
            };
            if (needsKey)
            {
                password = new PasswordBox { MaxLength = n.Raw.Auth == 7 ? 64 : 63, FontSize = 15,
                    Padding = new Thickness(9, 0, 9, 0), VerticalContentAlignment = VerticalAlignment.Center,
                    Foreground = Brushes.White, CaretBrush = Brushes.White, BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent };
                var field = C.Card(password);
                field.CornerRadius = new CornerRadius(9);
                field.Background = new SolidColorBrush(Color.FromArgb(103, 7, 16, 37));
                AutomationProperties.SetName(password, Ui.T("Wi-Fi 密码", "Wi-Fi 密碼", "Wi-Fi password"));
                C.Place(grid, field, 16, 98, 288, 38);
                password.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; submit(); } };
                password.Focus();
            }
            var confirm = ActionButton(n.Current ? Ui.T("断开连接", "中斷連線", "Disconnect") : Ui.T("连接", "連線", "Connect"), submit);
            if (!n.Current)
            {
                var face = (Border)confirm.Content;
                face.Background = Accent;
                confirm.MouseLeave += delegate { face.Background = Accent; };
            }
            C.Place(grid, confirm, 166, 157, 138, 37);
        }

        sealed class WifiError : Exception { public WifiError(string text) : base(text) { } }

        sealed class Network
        {
            public Guid Adapter;
            public Available Raw;
            public string Name, Hex;
            public bool Current { get { return (Raw.Flags & 1) != 0; } }
            public bool Saved { get { return (Raw.Flags & 2) != 0 && !String.IsNullOrEmpty(Raw.Profile); } }
            public bool Open { get { return Raw.Secure == 0 && Raw.Auth == 1 && Raw.Cipher == 0; } }
            bool Enterprise { get { return Raw.Auth == 3 || Raw.Auth == 6 || Raw.Auth == 8 || Raw.Auth == 11; } }
            public string Info
            {
                get
                {
                    string kind = Open ? Ui.T("开放", "開放", "Open") : Enterprise ? Ui.T("企业网络", "企業網路", "Enterprise") : Raw.Auth == 7 ? "WPA2" :
                        Raw.Auth == 9 ? "WPA3" : Raw.Auth == 10 ? Ui.T("增强开放", "增強型開放", "Enhanced Open") : Ui.T("加密", "加密", "Secured");
                    return (Current ? Ui.T("已连接 · ", "已連線 · ", "Connected · ") : Saved ? Ui.T("已保存 · ", "已儲存 · ", "Saved · ") : "") + kind + " · " + Raw.Signal + "%";
                }
            }
            public string Blocked
            {
                get
                {
                    if (Current) return null;
                    if (!Saved && Enterprise) return Ui.T("企业网络需要预先配置身份验证。", "企業網路需要先設定身分驗證。", "Set up authentication for this enterprise network first.");
                    if (Raw.Connectable == 0) return Ui.T("当前无法连接此网络，请刷新后重试。", "目前無法連線到此網路，請重新整理後再試。", "Can't connect to this network. Refresh and try again.");
                    if (Saved || Open || (Raw.Secure != 0 && Raw.Cipher == 4 && (Raw.Auth == 7 || Raw.Auth == 9))) return null;
                    return Ui.T("暂不支持此网络的安全类型。", "尚不支援此網路的安全性類型。", "This network's security type isn't supported.");
                }
            }
            public bool Matches(Network n)
            {
                return Adapter == n.Adapter && Hex == n.Hex && Raw.Auth == n.Raw.Auth &&
                    Raw.Cipher == n.Raw.Cipher && Raw.Secure == n.Raw.Secure && (!Saved || Raw.Profile == n.Raw.Profile);
            }
        }

        // Native Wi-Fi structures use 32-bit DWORD and BOOL even on x64.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct AdapterInfo
        {
            public Guid Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
            public int State;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Available
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile;
            public int Length;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Ssid;
            public int BssType, Count, Connectable, Reason, PhyCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public int[] PhyTypes;
            public int More, Signal, Secure, Auth, Cipher, Flags, Reserved;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Connection { public int Mode; public IntPtr Profile, Ssid, BssList; public int BssType, Flags; }

        const string Wlan = "wlanapi.dll";
        [DllImport(Wlan)] static extern int WlanOpenHandle(int v, IntPtr r, out int version, out IntPtr handle);
        [DllImport(Wlan)] static extern int WlanCloseHandle(IntPtr handle, IntPtr r);
        [DllImport(Wlan)] static extern void WlanFreeMemory(IntPtr data);
        [DllImport(Wlan)] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
        [DllImport(Wlan)] static extern int WlanQueryInterface(IntPtr h, ref Guid id, int op, IntPtr r, out int size, out IntPtr p, IntPtr type);
        [DllImport(Wlan)] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid id, int flags, IntPtr r, out IntPtr list);
        [DllImport(Wlan)] static extern int WlanScan(IntPtr h, ref Guid id, IntPtr ssid, IntPtr ie, IntPtr r);
        [DllImport(Wlan)] static extern int WlanConnect(IntPtr h, ref Guid id, ref Connection args, IntPtr r);
        [DllImport(Wlan)] static extern int WlanDisconnect(IntPtr h, ref Guid id, IntPtr r);

        static void Check(int code)
        {
            if (code == 0) return;
            throw new WifiError(code == 5 ? Ui.T("Wi-Fi 访问受限。\n请确认已允许桌面应用访问位置，再重试。", "Wi-Fi 存取受限。\n請允許桌面應用程式存取位置後再試。", "Wi-Fi access is restricted.\nAllow desktop apps to use your location, then try again.") :
                code == 1062 || code == 1060 ? Ui.T("Windows 无线网络服务未启动。", "Windows 無線網路服務尚未啟動。", "The Windows Wi-Fi service isn't running.") :
                code == unchecked((int)0x80342002) ? Ui.T("Wi-Fi 已关闭，请开启后重试。", "Wi-Fi 已關閉，請開啟後再試。", "Turn on Wi-Fi and try again.") :
                Ui.F("无线网络操作失败（{0}），请重试。", "無線網路操作失敗（{0}），請重試。", "Wi-Fi error {0}. Try again.", code));
        }

        static List<T> ReadList<T>(IntPtr data) where T : struct
        {
            try
            {
                var entries = new List<T>();
                int count = Marshal.ReadInt32(data), size = Marshal.SizeOf(typeof(T));
                for (int i = 0; i < count; i++)
                    entries.Add((T)Marshal.PtrToStructure(data + 8 + i * size, typeof(T)));
                return entries;
            }
            finally { WlanFreeMemory(data); }
        }

        static List<AdapterInfo> Adapters(IntPtr h)
        {
            IntPtr p;
            Check(WlanEnumInterfaces(h, IntPtr.Zero, out p));
            return ReadList<AdapterInfo>(p);
        }

        static bool RadioOn(IntPtr h, Guid id)
        {
            int size;
            IntPtr p;
            Check(WlanQueryInterface(h, ref id, 4, IntPtr.Zero, out size, out p, IntPtr.Zero));
            try
            {
                // WLAN_RADIO_STATE header, then (PHY index, software state, hardware state).
                int count = Math.Min(Marshal.ReadInt32(p), (size - 4) / 12);
                for (int i = 0; i < count; i++)
                    if (Marshal.ReadInt32(p, 8 + i * 12) == 1 && Marshal.ReadInt32(p, 12 + i * 12) != 2) return true;
                return false;
            }
            finally { WlanFreeMemory(p); }
        }

        static List<Network> Read(IntPtr h, Guid id)
        {
            IntPtr p;
            Check(WlanGetAvailableNetworkList(h, ref id, 0, IntPtr.Zero, out p));
            var list = new List<Network>();
            foreach (var n in ReadList<Available>(p))
            {
                if (n.BssType != 1 || n.Length < 1 || n.Length > 32) continue;
                string name = Encoding.UTF8.GetString(n.Ssid, 0, n.Length);
                name = new string(name.Select(c => Char.IsControl(c) || Char.GetUnicodeCategory(c) ==
                    System.Globalization.UnicodeCategory.Format ? '\uFFFD' : c).ToArray());
                list.Add(new Network { Raw = n, Adapter = id, Name = name,
                    Hex = BitConverter.ToString(n.Ssid, 0, n.Length).Replace("-", "") });
            }
            return list;
        }

        static List<Network> Query(bool scan, Network target, SecureString key, CancellationToken token)
        {
            int version;
            IntPtr h;
            Check(WlanOpenHandle(2, IntPtr.Zero, out version, out h));
            try
            {
                var devices = Adapters(h);
                if (devices.Count == 0) throw new WifiError(Ui.T("没有找到无线网卡，请检查设备。", "找不到無線網路介面卡，請檢查裝置。", "No Wi-Fi adapter found. Check your device."));
                var radios = devices.Where(a => a.State != 0 && RadioOn(h, a.Id)).Select(a => a.Id).ToList();
                if (radios.Count == 0) throw new WifiError(Ui.T("Wi-Fi 已关闭，请开启后重试。", "Wi-Fi 已關閉，請開啟後再試。", "Turn on Wi-Fi and try again."));
                token.ThrowIfCancellationRequested();
                if (scan)
                {
                    foreach (Guid radio in radios)
                    {
                        Guid id = radio;
                        Check(WlanScan(h, ref id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
                    }
                    if (token.WaitHandle.WaitOne(4000)) token.ThrowIfCancellationRequested();
                }
                if (target != null)
                {
                    Guid id = target.Adapter;
                    var fresh = Read(h, id).Find(target.Matches);
                    if (fresh == null || fresh.Current != target.Current || fresh.Blocked != null)
                        throw new WifiError(Ui.T("网络状态已变化，请刷新后重试。", "網路狀態已變更，請重新整理後再試。", "The network changed. Refresh and try again."));
                    token.ThrowIfCancellationRequested();
                    if (target.Current) Check(WlanDisconnect(h, ref id, IntPtr.Zero));
                    else Connect(h, target, key, token);
                    if (key != null) key.Dispose();
                    // WlanConnect returns before association. Verify only this user-initiated operation.
                    for (int i = 0; ; i++)
                    {
                        if (token.WaitHandle.WaitOne(750)) token.ThrowIfCancellationRequested();
                        if (target.Current ? Adapters(h).Any(a => a.Id == id && a.State == 4) :
                            Read(h, id).Any(n => n.Current && target.Matches(n))) break;
                        if (i == 19) throw new WifiError(target.Current ? Ui.T("未能确认断开，请刷新重试。", "無法確認是否已中斷連線，請重新整理後再試。", "Can't confirm disconnection. Refresh and try again.") :
                            Ui.T("未能确认连接，请检查网络和密码后重试。", "無法確認是否已連線，請檢查網路與密碼後再試。", "Can't confirm the connection. Check the network and password, then try again."));
                    }
                }
                token.ThrowIfCancellationRequested();
                return radios.SelectMany(id => Read(h, id)).ToList();
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
        }

        static void Connect(IntPtr h, Network n, SecureString password, CancellationToken token)
        {
            var args = new Connection { Mode = n.Saved ? 0 : 1, BssType = 1 };
            try
            {
                if (n.Saved) args.Profile = Marshal.StringToHGlobalUni(n.Raw.Profile);
                else args.Profile = TemporaryProfile(n, password);
                token.ThrowIfCancellationRequested();
                Check(WlanConnect(h, ref n.Adapter, ref args, IntPtr.Zero));
            }
            finally { if (args.Profile != IntPtr.Zero) Marshal.ZeroFreeGlobalAllocUnicode(args.Profile); }
        }

        // Only the selected security suite is permitted. No profile is saved or modified.
        static IntPtr TemporaryProfile(Network n, SecureString key)
        {
            if (n.Saved || n.Current || n.Blocked != null || (!n.Open && key == null))
                throw new WifiError(Ui.T("此网络需要其他认证方式。", "此網路需要其他驗證方式。", "This network requires a different sign-in method."));
            string auth = n.Open ? "open" : n.Raw.Auth == 9 ? "WPA3SAE" : "WPA2PSK";
            using (var xml = new SecureString())
            {
                Action<string> append = s => { foreach (char c in s) xml.AppendChar(c); };
                append("<WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\">" +
                    "<name>LumaDock-" + n.Hex + "</name><SSIDConfig><SSID><hex>" + n.Hex + "</hex></SSID></SSIDConfig>" +
                    "<connectionType>ESS</connectionType><connectionMode>manual</connectionMode><MSM><security>" +
                    "<authEncryption><authentication>" + auth + "</authentication><encryption>" +
                    (n.Open ? "none" : "AES") + "</encryption><useOneX>false</useOneX></authEncryption>");
                if (!n.Open)
                {
                    bool hex = key.Length == 64 && n.Raw.Auth == 7;
                    if (!hex && (key.Length < 8 || key.Length > 63)) throw new WifiError(Ui.T("密码长度不正确。", "密碼長度不正確。", "Invalid password length."));
                    append("<sharedKey><keyType>" + (hex ? "networkKey" : "passPhrase") +
                        "</keyType><protected>false</protected><keyMaterial>");
                    IntPtr value = Marshal.SecureStringToGlobalAllocUnicode(key);
                    try
                    {
                        for (int i = 0; i < key.Length; i++)
                        {
                            char c = (char)Marshal.ReadInt16(value, i * 2);
                            if (c < 32 || c > 126 || (hex && !Uri.IsHexDigit(c))) throw new WifiError(Ui.T("密码包含不支持的字符或格式。", "密碼含有不支援的字元或格式。", "Unsupported password characters or format."));
                            if (c == '&') append("&amp;");
                            else if (c == '<') append("&lt;");
                            else if (c == '>') append("&gt;");
                            else xml.AppendChar(c);
                        }
                    }
                    finally { Marshal.ZeroFreeGlobalAllocUnicode(value); }
                    append("</keyMaterial></sharedKey>");
                }
                append("</security></MSM></WLANProfile>");
                return Marshal.SecureStringToGlobalAllocUnicode(xml);
            }
        }
    }
}
