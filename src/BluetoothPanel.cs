using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using UI = LumaDock.ControlCenter;

namespace LumaDock
{
    internal sealed class BluetoothPanel : Grid
    {
        const string Protocols = "System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR " +
                                 "System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\"";
        const string Container = "System.Devices.Aep.ContainerId", Connected = "System.Devices.Aep.IsConnected";
        readonly Dictionary<string, DeviceInformation> found = new Dictionary<string, DeviceInformation>();
        readonly StackPanel rows = new StackPanel();
        readonly TextBlock notice = UI.Label("", 12);
        readonly DispatcherTimer deadline = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        readonly FrameworkElement refresh, radio;
        Dictionary<Guid, Audio> audio;
        DeviceWatcher watcher;
        int generation;

        public BluetoothPanel(Action back)
        {
            Width = 320; Height = 254;
            var title = UI.Label(Ui.T("蓝牙", "藍牙", "Bluetooth"), 16);
            title.FontWeight = FontWeights.SemiBold;
            UI.Place(this, UI.Button(Ui.T("返回", "返回", "Back"), UI.Icon("\uE76B", 15), () => { Stop(); back(); }), 0, 0, 34, 34);
            UI.Place(this, title, 46, 0, 132, 34);
            radio = UI.Radio(false, Refresh);
            UI.Place(this, radio, 196, 0, 80, 34);
            refresh = UI.Button(Ui.T("重新搜索", "重新搜尋", "Scan again"), UI.Icon("\uE72C", 16), Refresh);
            UI.Place(this, refresh, 286, 0, 34, 34);
            var scroll = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly };
            var style = new Style(typeof(ScrollBar));
            style.Setters.Add(new Setter(WidthProperty, 9.0));
            style.Setters.Add(new Setter(MinWidthProperty, 9.0));
            style.Setters.Add(new Setter(OpacityProperty, .35));
            style.Setters.Add(new Setter(MarginProperty, new Thickness(6, 4, 0, 4)));
            scroll.Resources.Add(typeof(ScrollBar), style);
            UI.Place(this, scroll, 0, 44, 320, 174);
            notice.TextWrapping = TextWrapping.Wrap;
            notice.Margin = new Thickness(5, 218, 5, 0);
            Children.Add(notice);
            deadline.Tick += delegate {
                Stop();
                notice.Text = rows.Children.Count == 0 ?
                    Ui.T("未发现设备，请开启配对模式后刷新。", "找不到裝置，請開啟配對模式後重新整理。", "No devices found. Enable pairing mode and refresh.") :
                    Ui.T("搜索已结束，点击刷新可重新搜索。", "搜尋結束，按重新整理可再次搜尋。", "Scan complete. Refresh to scan again.");
            };
            Loaded += delegate { if (IsVisible) Refresh(); };
            IsVisibleChanged += delegate { if (!IsVisible) Stop(); else if (IsLoaded) Refresh(); };
            Unloaded += delegate { Stop(); };
        }

        void Stop()
        {
            generation++;
            deadline.Stop();
            var old = watcher;
            watcher = null;
            if (old == null) return;
            old.Added -= Added;
            old.Updated -= Updated;
            old.Removed -= Removed;
            old.Stopped -= Stopped;
            try
            {
                if (old.Status == DeviceWatcherStatus.Started || old.Status == DeviceWatcherStatus.EnumerationCompleted)
                    old.Stop();
            }
            catch (InvalidOperationException) { }
            catch (COMException) { }
        }

        void Refresh() { Scan(null); }

        async void Scan(string message)
        {
            Stop();
            if (!IsVisible) return;
            int version = generation;
            found.Clear();
            rows.Children.Clear();
            notice.Text = message ?? Ui.T("正在搜索附近设备…", "正在搜尋附近的裝置…", "Scanning for nearby devices…");
            try
            {
                var radios = await DeviceAsync.Run(Radio.GetRadiosAsync());
                if (version != generation) return;
                var bluetooth = radios.Where(r => r.Kind == RadioKind.Bluetooth).ToList();
                if (bluetooth.Count == 0) { notice.Text = Ui.T("未检测到可用的蓝牙适配器。", "找不到可用的藍牙介面卡。", "No Bluetooth adapter found."); return; }
                if (!bluetooth.Any(r => r.State == RadioState.On))
                {
                    notice.Text = bluetooth.Any(r => r.State == RadioState.Off) ? Ui.T("请先打开蓝牙。", "請先開啟藍牙。", "Turn on Bluetooth first.") : Ui.T("蓝牙暂不可用，请检查适配器后刷新。", "無法使用藍牙，請檢查介面卡後重新整理。", "Bluetooth unavailable. Check the adapter and refresh.");
                    return;
                }
                var snapshot = await Task.Run(() => Audio.Read());
                if (version != generation) return;
                audio = snapshot;
                watcher = DeviceInformation.CreateWatcher(Protocols, new[] { Container, Connected }, DeviceInformationKind.AssociationEndpoint);
                watcher.Added += Added;
                watcher.Updated += Updated;
                watcher.Removed += Removed;
                watcher.Stopped += Stopped;
                watcher.Start();
                deadline.Start();
            }
            catch (Exception ex)
            {
                if (version != generation) return;
                Stop();
                notice.Text = Failure(ex, Ui.T("无法搜索设备，请检查蓝牙后刷新。", "無法搜尋裝置，請檢查藍牙後重新整理。", "Scan failed. Check Bluetooth and refresh."));
            }
        }

        static string Failure(Exception ex, string fallback)
        {
            return ex is UnauthorizedAccessException || ex.HResult == unchecked((int)0x80070005)
                ? Ui.T("Windows 拒绝访问蓝牙，请检查权限后刷新。", "Windows 拒絕了藍牙存取要求，請檢查權限後重新整理。", "Bluetooth access denied. Check permissions and refresh.") : fallback;
        }

        void Added(DeviceWatcher source, DeviceInformation info) { Change(source, () => found[info.Id] = info); }
        void Removed(DeviceWatcher source, DeviceInformationUpdate update) { Change(source, () => found.Remove(update.Id)); }
        void Updated(DeviceWatcher source, DeviceInformationUpdate update)
        {
            Change(source, () => {
                DeviceInformation device;
                if (found.TryGetValue(update.Id, out device)) device.Update(update);
            });
        }
        void Stopped(DeviceWatcher source, object args)
        {
            Dispatcher.BeginInvoke(new Action(() => {
                if (source != watcher) return;
                Stop();
                notice.Text = Ui.T("蓝牙搜索已中断，请检查权限或刷新。", "藍牙搜尋中斷，請檢查權限或重新整理。", "Scan interrupted. Check permissions or refresh.");
            }));
        }

        void Change(DeviceWatcher source, Action change)
        {
            Dispatcher.BeginInvoke(new Action(() => {
                if (source != watcher) return;
                try { change(); Render(); }
                catch (Exception ex) { notice.Text = Failure(ex, Ui.T("设备信息已变化，请刷新。", "裝置資訊已變更，請重新整理。", "Device details changed. Refresh the list.")); }
            }));
        }

        static Guid Group(DeviceInformation d)
        {
            object id;
            return d.Properties.TryGetValue(Container, out id) && id is Guid ? (Guid)id : Guid.Empty;
        }

        void Render()
        {
            var groups = new HashSet<Guid>();
            int index = 0;
            foreach (var d in found.Values.OrderByDescending(x => x.Pairing.IsPaired))
            {
                bool paired = d.Pairing.IsPaired;
                if (!paired && (!d.Pairing.CanPair || String.IsNullOrWhiteSpace(d.Name))) continue;
                var group = Group(d);
                if (group != Guid.Empty && !groups.Add(group)) continue;
                Audio endpoint;
                audio.TryGetValue(group, out endpoint);
                object state;
                bool connected = endpoint != null ? endpoint.Active : d.Properties.TryGetValue(Connected, out state) && true.Equals(state);
                string name = String.IsNullOrWhiteSpace(d.Name) ? Ui.T("未命名设备", "未命名裝置", "Unnamed device") : d.Name;
                string status = !paired ? Ui.T("配对", "配對", "Pair") :
                    connected ? Ui.T("已连接", "已連線", "Connected") :
                    endpoint != null ? Ui.T("连接", "連線", "Connect") : Ui.T("已配对", "已配對", "Paired");
                string key = d.Id + name + status;
                if (index < rows.Children.Count)
                {
                    if (key == (string)((Button)rows.Children[index]).Tag) { index++; continue; }
                    rows.Children.RemoveAt(index);
                }
                var button = Row(name, status, endpoint != null, connected, !paired || (!connected && endpoint != null), () => Select(d, endpoint));
                button.Tag = key;
                rows.Children.Insert(index++, button);
            }
            if (rows.Children.Count > index) rows.Children.RemoveRange(index, rows.Children.Count - index);
        }

        static Button Row(string name, string status, bool headset, bool connected, bool canConnect, Action click)
        {
            var content = new Grid();
            var badge = UI.Badge(UI.Icon(headset ? "\uE7F6" : "\uE702", 17));
            if (connected) badge.Background = new SolidColorBrush(Color.FromRgb(38, 129, 245));
            UI.Place(content, badge, 10, 9, 34, 34);
            var label = UI.Label(name, 13);
            label.Margin = new Thickness(54, 0, Ui.IsEnglish ? 91 : 76, 0);
            content.Children.Add(label);
            var action = UI.Label(status, 12);
            action.HorizontalAlignment = HorizontalAlignment.Right;
            action.Margin = new Thickness(0, 0, 16, 0);
            if (canConnect) action.Foreground = new SolidColorBrush(Color.FromRgb(170, 227, 255));
            content.Children.Add(action);
            var button = UI.Button(name + " · " + status, content, click);
            button.Height = 52;
            button.Margin = new Thickness(0, 0, 0, 8);
            return button;
        }

        async void Select(DeviceInformation device, Audio endpoint)
        {
            bool paired;
            try { paired = device.Pairing.IsPaired; }
            catch (Exception ex) { notice.Text = Failure(ex, Ui.T("设备状态已变化，请刷新。", "裝置狀態已變更，請重新整理。", "Device status changed. Refresh the list.")); return; }
            if (paired && (endpoint == null || endpoint.Active))
            {
                notice.Text = endpoint == null ? Ui.T("此设备由 Windows 自动管理连接。", "Windows 會自動管理此裝置的連線。", "Windows manages this connection automatically.") : Ui.T("音频设备已连接。", "音訊裝置已連線。", "Audio device connected.");
                return;
            }
            Stop();
            int version = generation;
            bool radioEnabled = radio.IsEnabled;
            rows.IsEnabled = refresh.IsEnabled = radio.IsEnabled = false;
            string result;
            try
            {
                if (!paired)
                {
                    notice.Text = Ui.T("正在配对，请按 Windows 提示确认。", "正在配對，請依照 Windows 提示確認。", "Pairing… Confirm when Windows prompts you.");
                    using (DeviceAsync.KeepOpen(this))
                    {
                        var pair = await DeviceAsync.Run(device.Pairing.PairAsync());
                        result = PairMessage(pair.Status);
                    }
                }
                else
                {
                    notice.Text = Ui.T("正在连接音频设备…", "正在連接音訊裝置…", "Connecting to audio device…");
                    bool sent = await Task.Run(() => endpoint.Connect());
                    result = sent ?
                        Ui.T("未确认连接，请检查设备后重试。", "無法確認是否已連線，請檢查裝置後再試。", "Connection unconfirmed. Check the device and retry.") :
                        Ui.T("驱动未接受连接请求，请检查设备后重试。", "驅動程式拒絕連線，請檢查裝置後再試。", "Driver rejected the request. Check the device and retry.");
                    for (int i = 0; sent && i < 8 && generation == version; i++)
                    {
                        await Task.Delay(950);
                        if (generation != version) return;
                        var current = await Task.Run(() => Audio.Read());
                        Audio active;
                        if (current.TryGetValue(Group(device), out active) && active.Active)
                        { result = Ui.T("音频设备已连接。", "音訊裝置已連線。", "Audio device connected."); break; }
                    }
                }
            }
            catch (Exception ex) { result = Failure(ex, Ui.T("操作未完成，请检查设备并重试。", "操作未完成，請檢查裝置後再試。", "Action failed. Check your device and try again.")); }
            finally { rows.IsEnabled = refresh.IsEnabled = true; radio.IsEnabled = radioEnabled; }
            if (generation == version) Scan(result);
        }

        static string PairMessage(DevicePairingResultStatus status)
        {
            switch (status)
            {
                case DevicePairingResultStatus.Paired: return Ui.T("配对完成，正在更新连接状态。", "配對完成，正在更新連線狀態。", "Paired. Updating connection status…");
                case DevicePairingResultStatus.AlreadyPaired: return Ui.T("已配对，正在更新连接状态。", "已配對，正在更新連線狀態。", "Already paired. Updating connection status…");
                case DevicePairingResultStatus.PairingCanceled: return Ui.T("已取消配对。", "已取消配對。", "Pairing canceled.");
                case DevicePairingResultStatus.AccessDenied: return Ui.T("Windows 拒绝配对，请检查权限。", "Windows 拒絕配對，請檢查權限。", "Windows denied pairing. Check permissions.");
                case DevicePairingResultStatus.AuthenticationTimeout: return Ui.T("确认超时，请重新进入配对模式。", "確認逾時，請重新進入配對模式。", "Confirmation timed out. Restart pairing mode.");
                case DevicePairingResultStatus.AuthenticationFailure: return Ui.T("身份验证失败，请核对配对码。", "身分驗證失敗，請核對配對碼。", "Authentication failed. Check the pairing code.");
                default: return Ui.T("配对未完成，请确认设备处于配对模式。", "配對未完成，請確認裝置處於配對模式。", "Pairing failed. Make sure pairing mode is on.");
            }
        }

        // Match by the Windows container GUID. Names are never used to route a connection.
        sealed class Audio
        {
            internal bool Active;
            readonly HashSet<string> adapters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            internal static Dictionary<Guid, Audio> Read()
            {
                var result = new Dictionary<Guid, Audio>();
                IDevices devices = null;
                IEndpoints endpoints = null;
                try
                {
                    devices = (IDevices)new Enumerator();
                    devices.EnumAudioEndpoints(0, 15, out endpoints);
                    uint count;
                    endpoints.GetCount(out count);
                    for (uint i = 0; i < count; i++)
                    {
                        IDevice endpoint = null;
                        IStore store = null;
                        object topology = null;
                        IConnector connector = null;
                        try
                        {
                            endpoints.Item(i, out endpoint);
                            endpoint.OpenPropertyStore(0, out store);
                            var key = new Key { Format = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), Id = 2 };
                            Variant value;
                            store.GetValue(ref key, out value);
                            Guid group;
                            try { group = value.Type == 72 && value.Pointer != IntPtr.Zero
                                ? (Guid)Marshal.PtrToStructure(value.Pointer, typeof(Guid)) : Guid.Empty; }
                            finally { PropVariantClear(ref value); }
                            if (group == Guid.Empty) continue;
                            Guid iid = typeof(ITopology).GUID;
                            endpoint.Activate(ref iid, 23, IntPtr.Zero, out topology);
                            ((ITopology)topology).GetConnector(0, out connector);
                            string adapter;
                            connector.GetDeviceIdConnectedTo(out adapter);
                            if (String.IsNullOrEmpty(adapter)) continue;
                            if (!adapter.StartsWith(@"{2}.\\?\bth", StringComparison.OrdinalIgnoreCase) &&
                                !adapter.StartsWith(@"{2}.\\?\apxenum", StringComparison.OrdinalIgnoreCase)) continue;
                            uint state;
                            endpoint.GetState(out state);
                            Audio a;
                            if (!result.TryGetValue(group, out a)) result[group] = a = new Audio();
                            a.Active |= state == 1;
                            a.adapters.Add(adapter);
                        }
                        catch (COMException) { }
                        finally { Release(connector); Release(topology); Release(store); Release(endpoint); }
                    }
                }
                catch (COMException) { } // A missing audio service must not prevent device pairing.
                finally { Release(endpoints); Release(devices); }
                return result;
            }

            internal bool Connect()
            {
                IDevices devices = (IDevices)new Enumerator();
                bool sent = false;
                try
                {
                    foreach (string id in adapters)
                    {
                        IDevice adapter = null;
                        object control = null;
                        try
                        {
                            devices.GetDevice(id, out adapter);
                            Guid iid = typeof(IKsControl).GUID;
                            adapter.Activate(ref iid, 23, IntPtr.Zero, out control);
                            // KSPROPSETID_BtAudio, KSPROPERTY_ONESHOT_RECONNECT, KSPROPERTY_TYPE_GET.
                            var property = new KsProperty { Set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), Id = 0, Flags = 1 };
                            int returned;
                            sent |= ((IKsControl)control).KsProperty(ref property, Marshal.SizeOf(property), IntPtr.Zero, 0, out returned) >= 0;
                        }
                        catch (COMException) { }
                        finally { Release(control); Release(adapter); }
                    }
                }
                finally { Release(devices); }
                return sent;
            }

            static void Release(object value) { if (value != null) Marshal.ReleaseComObject(value); }
            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
            [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IDevices
            {
                void EnumAudioEndpoints(int flow, uint state, out IEndpoints endpoints);
                void GetDefaultAudioEndpoint();
                void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice endpoint);
            }
            [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IEndpoints { void GetCount(out uint count); void Item(uint i, out IDevice endpoint); }
            [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IDevice
            {
                void Activate(ref Guid iid, int flags, IntPtr data, [MarshalAs(UnmanagedType.IUnknown)] out object result);
                void OpenPropertyStore(int access, out IStore store);
                void GetId();
                void GetState(out uint state);
            }
            [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface ITopology { void GetConnectorCount(); void GetConnector(uint index, out IConnector connector); }
            [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IConnector
            {
                void GetConnectorType(); void GetDataFlow(); void Unused3(); void Unused4();
                void IsConnected(); void GetConnectedTo(); void GetConnectorIdConnectedTo();
                void GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
            }
            [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IStore { void GetCount(); void GetAt(); void GetValue(ref Key key, out Variant value); }
            [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Format; public int Id; }
            [StructLayout(LayoutKind.Explicit, Size = 24)]
            struct Variant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public IntPtr Pointer; }
            [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
            [StructLayout(LayoutKind.Sequential)] struct KsProperty { public Guid Set; public int Id, Flags; }
            [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IKsControl
            {
                [PreserveSig] int KsProperty(ref KsProperty request, int size, IntPtr data, int bytes, out int returned);
            }
        }
    }
}
