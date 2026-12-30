using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

namespace LumaDock
{
    internal sealed partial class UsageMeter
    {
        const int ContentWidth = 342;
        static readonly Brush Dim = Icons.B("#C5D9E8FF"), Blue = Icons.B("#8CE5FF"), Lilac = Icons.B("#C9BBFF");
        static readonly Brush Line = Icons.B("#34E7F1FF"), Hover = Icons.B("#2DFFFFFF");
        static readonly Brush Warm = Icons.B("#FFD078"), Low = Icons.B("#FF978F");
        static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        static readonly DrawingImage Logo = MakeMark();

        static DrawingImage MakeMark()
        {
            var drawing = new DrawingGroup();
            using (var d = drawing.Open())
            {
                var cloud = Geometry.Parse("M8 29 C-2 29 -2 14 5 12 C6 4 14 1 20 5 C27 4 32 10 30 17 C35 24 28 30 23 29 Q16 33 8 29 Z");
                d.DrawGeometry(Icons.Gradient("#C8F6FF","#4B97FF"), new Pen(Icons.B("#ADDEFFFF"), 1), cloud);
                d.PushClip(cloud);
                d.DrawGeometry(Icons.Gradient("#245BDD","#453BB8"), null,
                    Geometry.Parse("M-2 23 Q6 16 16 22 Q27 28 35 13 L35 34 H-2 Z"));
                d.Pop();
                var pen = new Pen(Brushes.White, 2.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                d.DrawGeometry(null, pen, Geometry.Parse("M9 12 L14 16.5 L9 21 M17.5 21 L23 21"));
            }
            var image = new DrawingImage(drawing);
            image.Freeze();
            return image;
        }

        static Image Mark(double size) { return new Image { Source = Logo, Width = size, Height = size }; }
        static bool Available(CodexWindow w, DateTime now)
        {
            return w.Valid && !w.Expired && w.Remaining >= 0 && w.Remaining <= 100 && w.Reset > now;
        }

        static bool Expired(CodexWindow window, DateTime now)
        {
            return window.Expired || (window.Reset != DateTime.MinValue && window.Reset <= now);
        }

        static Brush Tint(CodexWindow w, DateTime now, Brush normal)
        {
            return !Available(w, now) ? Dim : w.Remaining <= 10 ? Low : w.Remaining <= 25 ? Warm : normal;
        }

        static string DurationLabel(CodexWindow w, bool week, bool compact)
        {
            int minutes = w.Minutes;
            if (week && (minutes == 10080 || minutes == 0)) return compact ? Ui.T("周","週","Wk") : Ui.T("每周","每週","Weekly");
            if (minutes <= 0) return Ui.T("短期","短期","Short-term");
            if (minutes % 1440 == 0) return minutes / 1440 + (compact ? "d" : Ui.T(" 天"," 天","d"));
            if (minutes % 60 == 0) return minutes / 60 + (compact ? "h" : Ui.T(" 小时"," 小時","h"));
            return minutes + (compact ? "m" : Ui.T(" 分钟"," 分鐘","m"));
        }

        static string Percent(CodexWindow w)
        {
            if (w.Remaining > 0 && w.Remaining < 1) return "<1%";
            if (w.Remaining > 99 && w.Remaining < 100) return ">99%";
            return w.Remaining.ToString("0", CultureInfo.InvariantCulture) + "%";
        }

        static string Stamp(DateTime when, DateTime now)
        {
            if (when == DateTime.MinValue) return Ui.T("暂无记录","尚無紀錄","No data");
            string day = when.Date == now.Date ? Ui.T("今天","今天","Today") : when.Date == now.Date.AddDays(1) ? Ui.T("明天","明天","Tomorrow") :
                when.ToString(when.Year == now.Year ? Ui.T("M月d日","M月d日","MMM d") : Ui.T("yyyy/M/d","yyyy/M/d","MMM d, yyyy"), Ui.Culture);
            return day + when.ToString(" HH:mm", Ui.Culture);
        }

        static string Count(long n) { return n.ToString("N0", Ui.Culture); }

        static TextBlock Text(string text, double size, Brush brush, bool bold = false)
        {
            var t = new TextBlock { Text = text, FontSize = size, Foreground = brush, FontFamily = Font,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
            Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
            return t;
        }

        static Viewbox Fit(UIElement content, double width)
        {
            return new Viewbox { Child = content, MaxWidth = width, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        }

        static void Pair(Panel root, FrameworkElement label, FrameworkElement value, double height)
        {
            var row = new Grid { Height = height };
            label.HorizontalAlignment = HorizontalAlignment.Left;
            value.HorizontalAlignment = HorizontalAlignment.Right;
            row.Children.Add(label);
            row.Children.Add(value);
            root.Children.Add(row);
        }

        static void Row(Panel root, string label, string value, Brush color, bool minor = false)
        {
            Pair(root, Text(label, minor ? 11.5 : 12.5, color),
                Fit(Text(value, minor ? 11.5 : 13, minor ? Dim : Brushes.White, !minor), minor ? 218 : 192), minor ? 19 : 23);
        }

        static void Rule(Panel root)
        {
            root.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 9, 0, 9) });
        }

        static Viewbox Ring(CodexWindow window, Brush color, double size)
        {
            const double radius = 31;
            var ring = new Grid { Width = 70, Height = 70 };
            ring.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = Line, StrokeThickness = 5, Width = 67, Height = 67 });
            double ratio = window.Remaining / 100;
            if (ratio > 0)
            {
                double angle = Math.Min(.99999, ratio) * 2 * Math.PI;
                var arc = new StreamGeometry();
                using (var path = arc.Open())
                {
                    path.BeginFigure(new Point(35, 4), false, false);
                    path.ArcTo(new Point(35 + radius * Math.Sin(angle), 35 - radius * Math.Cos(angle)),
                        new Size(radius, radius), 0, ratio > .5, SweepDirection.Clockwise, true, false);
                }
                arc.Freeze();
                var start = ((SolidColorBrush)color).Color;
                var finish = color == Blue ? Icons.ColorOf("#518FFF") : color == Lilac ? Icons.ColorOf("#9565FF") : start;
                ring.Children.Add(new Path { Data = arc, Stroke = new LinearGradientBrush(start, finish, 110),
                    StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            }
            var label = Text(Percent(window), 18, Brushes.White, true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            ring.Children.Add(label);
            return new Viewbox { Width = size, Height = size, Child = ring };
        }

        static void Quotas(Panel root, CodexLimits limits, DateTime now, bool loading)
        {
            var heading = new StackPanel { Orientation = Orientation.Horizontal };
            heading.Children.Add(Mark(25));
            var name = Text("Codex", 17, Brushes.White, true);
            name.Margin = new Thickness(7, 0, 8, 0);
            heading.Children.Add(name);
            if (!String.IsNullOrWhiteSpace(limits.Plan))
                heading.Children.Add(new Border { Child = Fit(Text(limits.Plan, 11.5, Blue, true), 84),
                    Background = Icons.B("#2548ACFF"), BorderBrush = Icons.B("#3877CBFF"), BorderThickness = new Thickness(1),
                    Padding = new Thickness(7, 1, 7, 2), CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Center });
            string stamp = limits.Updated == DateTime.MinValue ? Ui.T("本机快照","本機快照","Local snapshot") :
                Ui.F("本机快照  {0}","本機快照  {0}","Local · {0}",Stamp(limits.Updated, now));
            Pair(root, heading, Fit(Text(stamp, 11.5, Dim), 145), 28);

            bool first = Available(limits.Short, now), second = Available(limits.Weekly, now);
            var area = new Grid { Margin = new Thickness(0, 11, 0, 0) };
            root.Children.Add(new Border { Background = Icons.Gradient("#16BDDFFF", "#097F92FF"),
                BorderBrush = Icons.B("#20E8EFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(15),
                Margin = new Thickness(0, 10, 0, 10), Padding = new Thickness(0, 0, 0, 11), Child = area });
            if (!first && !second)
            {
                string hint = loading ? Ui.T("正在读取本机额度…","正在讀取本機額度…","Reading local usage limits…") :
                    Expired(limits.Short, now) || Expired(limits.Weekly, now) ?
                    Ui.T("已到重置时间，等待新的额度记录。","額度已重設，正在等候新的紀錄。","Waiting for updated limits after reset.") :
                    Ui.T("本机记录中暂无 Codex 额度信息。","本機尚無 Codex 額度紀錄。","No Codex limits recorded on this device.");
                var text = Text(hint, 12.5, Dim);
                text.TextAlignment = TextAlignment.Center;
                area.Children.Add(text);
                return;
            }

            if (first && second)
            {
                var columns = new UniformGrid { Columns = 2 };
                foreach (var window in new[] { limits.Short, limits.Weekly })
                {
                    bool week = window == limits.Weekly;
                    var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    var title = Text(Ui.F("{0}额度剩余","{0}剩餘額度","{0} quota left",DurationLabel(window, week, false)), 12.5, Brushes.White, true);
                    title.TextAlignment = TextAlignment.Center;
                    var ring = Ring(window, Tint(window, now, week ? Lilac : Blue), 66);
                    ring.Margin = new Thickness(0, 6, 0, 5);
                    var reset = Text(Ui.F("{0} 重置","{0} 重設","Reset · {0}",Stamp(window.Reset, now)), 11.5, Dim);
                    reset.TextAlignment = TextAlignment.Center;
                    stack.Children.Add(title); stack.Children.Add(ring); stack.Children.Add(reset);
                    columns.Children.Add(stack);
                }
                area.Children.Add(columns);
                area.Children.Add(new Border { Width = 1, Height = 78, Background = Line });
                return;
            }

            var current = first ? limits.Short : limits.Weekly;
            var other = first ? limits.Weekly : limits.Short;
            var color = Tint(current, now, first ? Blue : Lilac);
            var single = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 0, 0) };
            single.Children.Add(Ring(current, color, 77));
            var body = new StackPanel { Margin = new Thickness(17, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            body.Children.Add(Text(Ui.F("{0}额度剩余","{0}剩餘額度","{0} quota left",DurationLabel(current, !first, false)), 15, Brushes.White, true));
            var timing = Text(Ui.F("{0} 重置","{0} 重設","Reset · {0}",Stamp(current.Reset, now)), 13, color);
            timing.Margin = new Thickness(0, 3, 0, 5);
            body.Children.Add(timing);
            var period = DurationLabel(other, first, false);
            body.Children.Add(Text(Expired(other, now) ?
                Ui.F("{0}额度已到重置时间，等待更新","{0}額度已到重設時間，等候更新","{0} quota · Awaiting update",period) :
                Ui.F("{0}额度暂无记录","{0}額度尚無紀錄","{0} quota · No data",period), 11.5, Dim));
            single.Children.Add(body);
            area.Children.Add(single);
        }

        static void Provider(Panel root, string label, string today, string all, bool caption = false)
        {
            var row = new Grid { Height = 21 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(Text(label, caption ? 11.5 : 12.5, Dim));
            int col = 1;
            foreach (var item in new[] { today, all })
            {
                var text = Fit(Text(item, caption ? 11.5 : 12.5, caption ? Dim : Brushes.White, !caption), 114);
                Grid.SetColumn(text, col++);
                row.Children.Add(text);
            }
            root.Children.Add(row);
        }

        internal static FrameworkElement Details(TokenReport r)
        {
            var panel = new StackPanel { Width = ContentWidth };
            var now = DateTime.Now;
            Quotas(panel, r == null ? new CodexLimits() : r.Limits, now, r == null || r.Loading);
            if (r == null || r.All.Total == 0)
            {
                string status = r == null || r.Loading ? Ui.T("正在汇总本机用量…","正在彙整本機用量…","Calculating local usage…") :
                    r.Partial ? Ui.T("本机用量记录暂时无法读取","暫時無法讀取本機用量紀錄","Local usage is temporarily unavailable") :
                    Ui.T("尚无本机用量记录","尚無本機用量紀錄","No local usage yet");
                panel.Children.Add(Text(status, 14, Brushes.White, true));
                panel.Children.Add(Text(Ui.T("统计来源为 Codex 和 Claude Code","統計來源為 Codex 和 Claude Code","Based on Codex and Claude Code records"), 12, Dim));
                return panel;
            }
            var t = r.Today;
            var total = Text(Count(t.Total), 22, Brushes.White, true);
            total.Inlines.Add(new Run("  tokens") { FontSize = 12, Foreground = Dim, FontWeight = FontWeights.Normal });
            Pair(panel, Text(Ui.T("今日用量","今日用量","Today"), 14, Brushes.White, true), Fit(total, 248), 31);
            var gauge = new Border { Height = 5, Background = t.Total == 0 ? Line : Lilac,
                CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 6, 0, 6) };
            if (t.Input > 0 && t.Total > 0)
                gauge.Child = new Border { Background = Blue, Width = Math.Min(ContentWidth, ContentWidth * (double)t.Input / t.Total),
                    CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
            panel.Children.Add(gauge);
            Row(panel, Ui.T("输入","輸入","Input"), Count(t.Input), Blue);
            Row(panel, Ui.T("    含缓存命中 / 写入","    含快取命中 / 寫入","    Cache read / write"), Count(t.Cached) + "  /  " + Count(t.CacheWrite), Dim, true);
            Row(panel, Ui.T("输出","輸出","Output"), Count(t.Output), Lilac);
            Row(panel, Ui.T("    含推理","    含推理","    Reasoning"), Count(t.Reasoning), Dim, true);
            Rule(panel);
            Provider(panel, Ui.T("本机统计","本機統計","Local usage"), Ui.T("今日","今日","Today"), Ui.T("累计","累計","All time"), true);
            if (r.Codex.Total > 0) Provider(panel, "Codex", Count(r.CodexToday.Total), Count(r.Codex.Total));
            if (r.Claude.Total > 0) Provider(panel, "Claude Code", Count(r.ClaudeToday.Total), Count(r.Claude.Total));
            Rule(panel);
            Row(panel, Ui.F("最近会话 · {0}","最近對話 · {0}","Latest · {0}",r.LatestProvider), Count(r.Latest.Total), Dim);
            Row(panel, Ui.T("本月","本月","This month"), Count(r.Month.Total), Dim);
            Row(panel, Ui.T("本机累计","本機累計","Local total"), Count(r.All.Total), Dim);
            var note = Text(r.Loading ? Ui.T("正在汇总历史记录，统计可能不完整","正在彙整歷史紀錄，統計可能不完整","Loading history. Totals may be incomplete.") :
                r.Partial ? Ui.T("部分记录不可用，统计可能不完整","部分紀錄無法讀取，統計可能不完整","Some records are missing. Totals may be incomplete.") :
                Ui.F("最近记录  {0}   ·   仅统计本机用量","最近紀錄  {0}   ·   僅統計本機用量","Last record · {0}   ·   This device only",Stamp(r.LastUpdate, now)), 11.5, r.Partial ? Warm : Dim);
            note.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(note);
            return panel;
        }
    }
}
