using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LumaDock
{
    internal sealed class Launcher : Grid
    {
        const int Rows=4, Columns=5, PageSize=Rows*Columns;
        readonly string[] categories = {
            Ui.T("常用","常用","Top"), Ui.T("设计","設計","Design"), Ui.T("办公","辦公","Office"),
            Ui.T("网络","網路","Online"), Ui.T("影音","影音","Media"), Ui.T("游戏","遊戲","Games"),
            Ui.T("工具","工具","Tools"), Ui.T("系统","系統","System"), Ui.T("全部","全部","All")
        };
        static readonly Regex[] Groups = {
            new Regex("设计|画图|绘图|图像|照片|截图|剪映|設計|小畫家|繪圖|圖像|相片|剪取|Adobe|Blender|Figma|Canva|Rhino|CAD|Sketch|Affinity|Krita|Inkscape|Photoshop|GIMP", RegexOptions.IgnoreCase),
            new Regex("辦公|文件|會議|筆記|釘釘|飛書|信箱|行事曆|办公|文档|会议|笔记|钉钉|飞书|邮箱|日历|便笺|Office|Excel|PowerPoint|Word|WPS|Outlook|OneNote|Notion|PDF|Teams|Zoom", RegexOptions.IgnoreCase),
            new Regex("瀏覽器|網路|下載|浏览器|微信|网盘|网银|迅雷|下载|网络|QQ$|Chrome|Edge|Firefox|Opera|Vivaldi|Discord|Telegram|WeChat|ChatGPT|Claude|Copilot", RegexOptions.IgnoreCase),
            new Regex("音樂|音訊|影片|錄音|音乐|音频|视频|影音|播放|电视|电影|剪辑|录音|哔哩|爱奇艺|Spotify|iTunes|OBS|VLC|Audacity|Player|Bilibili", RegexOptions.IgnoreCase),
            new Regex("遊戲|遊樂場|游戏|手游|战网|棋牌|Steam|Epic|Xbox|Minecraft|Game|Solitaire|Ubisoft|Riot", RegexOptions.IgnoreCase),
            new Regex("設定|系統|檔案總管|控制台|終端機|工作管理員|设置|系统|资源管理器|管理工具|任务管理|命令提示|终端|控制面板|安全中心|注册表|设备管理|事件查看|远程桌面|磁盘|防火墙|Windows|PowerShell|Microsoft Store|Terminal|File Explorer|Settings", RegexOptions.IgnoreCase)
        };
        static readonly Regex Common = new Regex("^(檔案總管|終端機|設定|小算盤|剪取工具|相片|記事本|小畫家|相機|文件资源管理器|资源管理器|微信|QQ|Microsoft Edge|Google Chrome|Firefox|ChatGPT|Claude|终端|设置|计算器|截图工具|照片|记事本|画图|时钟|天气|相机|Microsoft Store|Calculator|Notepad|Settings|Terminal|Paint|Photos|Clock|Camera)$", RegexOptions.IgnoreCase);
        static readonly Brush Faint=Icons.B("#B7F4F5FA"), Accent=Icons.B("#2DFFFFFF"), Inactive=Icons.B("#61FFFFFF");
        static readonly ControlTemplate TileStyle = MakeTemplate();

        readonly List<Pin> pins, apps;
        readonly Action<Pin> launch, togglePin;
        readonly TextBox search = new TextBox();
        readonly UniformGrid tabs = new UniformGrid { Rows = 1 };
        readonly Grid stage = new Grid { ClipToBounds=true };
        UniformGrid tiles;
        readonly TextBlock count = Label("", 11);
        readonly TextBlock empty = Label(Ui.T("没有找到应用","找不到應用程式","No apps found"), 15);
        readonly StackPanel pager = new StackPanel { Orientation = Orientation.Horizontal };
        List<Pin> results;
        int category, page;
        bool loading;

        public Launcher(List<Pin> pinned, Action<Pin> launch, Action<Pin> togglePin)
        {
            pins = pinned;
            this.launch = launch;
            this.togglePin = togglePin;
            loading=!Pin.CatalogReady;
            apps = loading?new List<Pin>():Pin.Apps().OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            category=categories.Length-1;
            Width=Math.Max(728,Math.Min(812,Math.Round(Display.WorkArea.Width*.57)));
            Height=36+46+Rows*96+28;
            TextElement.SetFontFamily(this, Ui.Font);
            foreach (int h in new[] { 36, 46, Rows*96, 28 })
                RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
            AddRow(SearchBox(), 0);
            tabs.Width=Ui.IsEnglish?610:524;
            for (int i = 0; i < categories.Length; i++)
            {
                int index = i;
                var tab = Tile(Label(categories[i], 12), categories[i]);
                tab.Margin = new Thickness(2, 10, 2, 10);
                tab.Click += delegate {
                    category = index;
                    if (search.Text.Length != 0) search.Clear();
                    else Filter();
                };
                tabs.Children.Add(tab);
            }
            AddRow(tabs, 1);
            AddRow(stage, 2);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Foreground = Faint;
            AddRow(empty, 2);
            AddRow(Footer(), 3);
            int wheel=0;
            PreviewMouseWheel += (s, e) => {
                wheel = Math.Sign(wheel)==Math.Sign(e.Delta)?wheel+e.Delta:e.Delta;
                if(Math.Abs(wheel)>=120){Turn(wheel>0?-1:1);wheel=0;}
                e.Handled=true;
            };
            PreviewKeyDown += (s, e) => {
                if (e.Key == Key.PageDown || e.Key == Key.PageUp)
                {
                    Turn(e.Key == Key.PageUp ? -1 : 1);
                    e.Handled = true;
                }
            };
            Loaded += async delegate {
                search.Focus();
                if(!loading)return;
                var list=await Pin.LoadApps();
                if(!IsLoaded || !loading)return;
                loading=false;
                apps.AddRange(list.OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase));
                Filter();
            };
            Filter();
        }

        void AddRow(UIElement child, int row)
        {
            SetRow(child, row);
            Children.Add(child);
        }

        Border SearchBox()
        {
            var line = new DockPanel { Margin = new Thickness(11, 0, 4, 0) };
            var glass = new Border {
                Child = line, Width=296, Height=34, Background=Icons.B("#1CFFFFFF"),
                BorderBrush = Icons.B("#22FFFFFF"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(13)
            };
            var icon = Glyph("\uE721");
            icon.Margin = new Thickness(0, 0, 8, 0);
            line.Children.Add(icon);
            var clear = Tile(Glyph("\uE711"), Ui.T("清空搜索","清除搜尋","Clear search"));
            clear.Width = 26;
            clear.Height = 26;
            clear.Visibility = Visibility.Hidden;
            DockPanel.SetDock(clear, Dock.Right);
            line.Children.Add(clear);
            var hint = Label(Ui.T("搜索全部应用","搜尋所有應用程式","Search all apps"), 13);
            hint.Margin = new Thickness(2, 0, 0, 0);
            hint.Foreground = Faint;
            hint.IsHitTestVisible = false;
            search.FontSize = 13;
            search.BorderThickness = new Thickness(0);
            search.Background = Brushes.Transparent;
            search.Foreground = search.CaretBrush = Brushes.White;
            search.VerticalContentAlignment = VerticalAlignment.Center;
            line.Children.Add(new Grid { Children = { hint, search } });
            clear.Click += delegate { search.Clear(); search.Focus(); };
            search.TextChanged += delegate {
                bool typing = search.Text.Length != 0;
                hint.Visibility = typing ? Visibility.Hidden : Visibility.Visible;
                clear.Visibility = typing ? Visibility.Visible : Visibility.Hidden;
                Filter();
            };
            search.KeyDown += (s, e) => {
                if (e.Key == Key.Enter && tiles.Children.Count > 0)
                {
                    e.Handled = true;
                    launch(results[page * PageSize]);
                }
                else if (e.Key == Key.Down && tiles.Children.Count > 0)
                {
                    e.Handled = true;
                    tiles.Children[0].Focus();
                }
            };
            return glass;
        }

        DockPanel Footer()
        {
            var footer = new DockPanel { Margin = new Thickness(6, 0, 6, 0) };
            count.Foreground = Faint;
            count.TextTrimming = TextTrimming.CharacterEllipsis;
            count.Width = 186;
            footer.Children.Add(count);
            var help = Label(Ui.T("右键固定或取消固定","按右鍵釘選或取消釘選","Right-click to pin/unpin"), 11);
            help.Foreground = Faint;
            help.Width = 186;
            help.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(help, Dock.Right);
            footer.Children.Add(help);
            pager.HorizontalAlignment = HorizontalAlignment.Center;
            footer.Children.Add(pager);
            return footer;
        }

        void Pages(int pages)
        {
            pager.Children.Clear();
            if(pages<2)return;
            // Keep hit targets large even on systems with hundreds of shell entries.
            int first=Math.Max(0,Math.Min(page-4,pages-9));
            int end=Math.Min(first+9,pages);
            for(int i=first-1;i<=end;i++){
                int index=i==first-1?page-1:i==end?page+1:i;
                bool arrow=i<first || i==end;
                var dot=new Border{Width=7,Height=7,CornerRadius=new CornerRadius(4),Background=index==page?Brushes.White:Inactive};
                var button=Tile(arrow?(UIElement)Glyph(i<first?"\uE76B":"\uE76C"):dot,arrow?
                    (i<first?Ui.T("上一页","上一頁","Previous page"):Ui.T("下一页","下一頁","Next page")):
                    Ui.F("第 {0} 页，共 {1} 页","第 {0} 頁，共 {1} 頁","Page {0} of {1}",index+1,pages));
                button.Width=arrow?29:20;
                button.IsEnabled=index>=0 && index<pages;
                button.Click+=delegate{Turn(index-page);};
                pager.Children.Add(button);
            }
        }

        static int Group(Pin pin)
        {
            for (int i = 0; i < Groups.Length; i++)
                if (Groups[i].IsMatch(pin.Name)) return i == 5 ? 7 : i + 1;
            return 6;
        }

        void Filter()
        {
            string query = search.Text.Trim();
            int active = query.Length > 0 ? categories.Length - 1 : category;
            for (int i = 0; i < tabs.Children.Count; i++)
                ((Button)tabs.Children[i]).Background = i == active ? Accent : Brushes.Transparent;

            bool all=active==categories.Length-1;
            if (active == 0 || all)
            {
                // Keep the user's pin order on page one, including custom shortcuts.
                results = pins.Where(p=>p.Name.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
                var keys = new HashSet<string>(results.Select(p => Pin.Key(p.Path)));
                foreach (var app in apps)
                {
                    if (!all && results.Count >= PageSize) break;
                    if (all ? app.Name.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)<0 : !Common.IsMatch(app.Name))continue;
                    if (all ? !keys.Contains(Pin.Key(app.Path)) : keys.Add(Pin.Key(app.Path))) results.Add(app);
                }
            }
            else
            {
                results = apps.Where(p => Group(p)==active).ToList();
            }
            page = 0;
            DrawPage();
        }

        void Turn(int delta)
        {
            if (delta==0 || page + delta < 0 || (page + delta) * PageSize >= results.Count) return;
            page += delta;
            DrawPage(Math.Sign(delta));
        }

        void DrawPage(int direction=0)
        {
            int pages = (results.Count + PageSize - 1) / PageSize;
            count.Text = Ui.F("{0} 个应用","{0} 個應用程式",results.Count==1 ? "{0} app" : "{0} apps",results.Count);
            if(loading)
                count.Text=Ui.T("正在载入应用…","正在載入應用程式…","Loading apps…");
            empty.Visibility = results.Count == 0 && !loading ? Visibility.Visible : Visibility.Hidden;
            Pages(pages);
            var old=tiles;
            bool keepFocus=old!=null && old.IsKeyboardFocusWithin;
            stage.Children.Clear();
            tiles=new UniformGrid { Columns = Columns, Rows = Rows };
            stage.Children.Add(tiles);
            foreach (var app in results.Skip(page * PageSize).Take(PageSize))
            {
                var icon = new Image { Width = 48, Height = 48 };
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                var caption = Label(app.Name, 12);
                caption.Width = Math.Floor(Width/Columns)-18;
                caption.Margin = new Thickness(0, 6, 0, 0);
                caption.TextTrimming = TextTrimming.CharacterEllipsis;
                caption.TextAlignment = TextAlignment.Center;
                var button = Tile(new StackPanel { Children = { icon, caption } }, app.Name);
                button.Margin = new Thickness(6,3,6,3);
                var zoom=new ScaleTransform();
                icon.RenderTransformOrigin=new Point(.5,.65);icon.RenderTransform=zoom;
                button.MouseEnter+=delegate{DeskSurface.Zoom(zoom,1.09);};
                button.MouseLeave+=delegate{DeskSurface.Zoom(zoom,1);};
                button.PreviewMouseLeftButtonDown+=delegate{DeskSurface.Zoom(zoom,.92);};
                button.PreviewMouseLeftButtonUp+=delegate{DeskSurface.Zoom(zoom,button.IsMouseOver?1.09:1);};
                button.Click += delegate { launch(app); };
                button.MouseRightButtonUp += (s, e) => {
                    e.Handled = true;
                    string key = Pin.Key(app.Path);
                    var existing = pins.FirstOrDefault(p => Pin.Key(p.Path) == key);
                    togglePin(existing ?? app);
                    if (category == 0 && search.Text.Length == 0) Filter();
                    count.Text = (pins.Any(p => Pin.Key(p.Path) == key) ? Ui.T("已固定  ","已釘選  ","Pinned  ") :
                        Ui.T("未固定  ","未釘選  ","Unpinned  ")) + app.Name;
                };
                tiles.Children.Add(button);
                // Shell icon extraction can be slow. Let keyboard and mouse input preempt it.
                if (!IsLoaded) icon.Source = Icons.Get(app,true);
                else Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    if (IsLoaded && tiles.Children.Contains(button)) icon.Source = Icons.Get(app,true);
                }));
            }
            if(keepFocus && tiles.Children.Count!=0)tiles.Children[0].Focus();
            if(direction==0 || !IsLoaded || !SystemParameters.ClientAreaAnimation)return;
            old.IsHitTestVisible=false;
            KeyboardNavigation.SetTabNavigation(old,KeyboardNavigationMode.None);
            stage.Children.Insert(0,old);
            Slide(old,0,-direction*Width);
            Slide(tiles,direction*Width,0);
        }

        void Slide(UniformGrid row,double from,double to)
        {
            var move=new TranslateTransform();
            row.RenderTransform=move;
            var motion=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(230)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            if(to!=0)motion.Completed+=delegate{stage.Children.Remove(row);};
            move.BeginAnimation(TranslateTransform.XProperty,motion);
        }

        static TextBlock Label(string text, double size)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        }

        static TextBlock Glyph(string code)
        {
            var glyph = Label(code, 13);
            glyph.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            return glyph;
        }

        static Button Tile(UIElement child, string name)
        {
            var button = new Button { Content = child, Template = TileStyle, Background = Brushes.Transparent, ToolTip = name, Cursor = Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            return button;
        }

        static ControlTemplate MakeTemplate()
        {
            var frame = new FrameworkElementFactory(typeof(Border), "frame");
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            frame.AppendChild(content);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            foreach (var property in new[] { IsMouseOverProperty, IsKeyboardFocusedProperty })
            {
                var trigger = new Trigger { Property = property, Value = true };
                trigger.Setters.Add(new Setter(Border.BackgroundProperty, Icons.B("#25FFFFFF"), "frame"));
                template.Triggers.Add(trigger);
            }
            template.Triggers.Add(new Trigger { Property = IsEnabledProperty, Value = false, Setters = { new Setter(OpacityProperty, .3) } });
            template.Triggers.Add(new Trigger { Property = ButtonBase.IsPressedProperty, Value = true, Setters = { new Setter(OpacityProperty, .65) } });
            return template;
        }
    }
}
