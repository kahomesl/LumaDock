using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumaDock
{
    // A non-activating popup keeps keyboard focus in the current application.
    internal sealed partial class UsageMeter : Border
    {
        static readonly TokenReader reader = new TokenReader();
        readonly TextBlock primary = Text("", 12.5, Blue, true), weekly = Text("", 12.5, Lilac, true);
        readonly TextBlock tokens = Text("", 12.5, Brushes.White, true);
        readonly DispatcherTimer refresh = new DispatcherTimer(DispatcherPriority.Background);
        readonly DispatcherTimer hover = new DispatcherTimer();
        readonly Popup popup = new Popup { Placement = PlacementMode.Bottom, AllowsTransparency = true,
            StaysOpen = true, Focusable = false, VerticalOffset = -2 };
        TokenReport report;
        bool updating,compact;
        double summaryWidth;
        internal bool Showing {get{return popup.IsOpen;}}
        DateTime updated;
        internal bool Compact {
            set {
                if(compact==value && summaryWidth==Display.Width)return;
                compact=value;
                var elements=((StackPanel)Child).Children;
                var visibility=value?Visibility.Collapsed:Visibility.Visible;
                for(int i=1;i<elements.Count;i++)
                    if(elements[i]!=weekly)elements[i].Visibility=visibility;
                Summary();
            }
        }

        public UsageMeter()
        {
            CornerRadius = new CornerRadius(8);
            Height = 27;
            Padding = new Thickness(8, 0, 8, 0);
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            primary.Margin = new Thickness(5, 0, 0, 0);
            weekly.Margin = new Thickness(7, 0, 0, 0);
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = {
                StatusArt.View(StatusArt.Cloud,21), primary, weekly, new Border { Width = 1, Height = 13, Background = Line, Margin = new Thickness(7, 0, 7, 0) }, tokens
            } };
            Summary();
            popup.PlacementTarget = this;
            SizeChanged += delegate {
                if (popup.IsOpen && popup.Child != null && popup.Child.RenderSize.Width > 0)
                    popup.HorizontalOffset = (ActualWidth - popup.Child.RenderSize.Width) / 2;
            };
            StatusArt.Feedback(this,((StackPanel)Child).Children[0] as Image);
            MouseEnter += delegate { Schedule(145); };
            MouseLeave += delegate { Schedule(200); };
            MouseLeftButtonDown += (s, e) => { hover.Stop(); Open(); e.Handled = true; };
            hover.Tick += delegate {
                hover.Stop();
                if (IsMouseOver) Open();
                else if (popup.Child == null || !popup.Child.IsMouseOver) Close();
            };
            refresh.Tick += delegate { Refresh(); };
            IsVisibleChanged += delegate {
                if (IsVisible) Next(450);
                else { refresh.Stop(); Close(); }
            };
            Unloaded += delegate { refresh.Stop(); Close(); };
        }

        void Summary()
        {
            var limits = report == null ? new CodexLimits() : report.Limits;
            var now = DateTime.Now;
            var width = summaryWidth = Display.Width;
            var first = limits.Short;
            var week = limits.Weekly;
            bool onlyWeek = !Available(first, now) && Available(week, now);
            var main = onlyWeek ? week : first;
            bool both = !onlyWeek && Available(week, now) && width >= 810;
            string label = DurationLabel(main, onlyWeek, true);
            primary.Text = Available(main, now) ? label + (width < 810 ? " " : Ui.T("余 ","餘 "," ")) + Percent(main) :
                report == null || report.Loading ? "Codex" : Ui.T("余量 —","餘額 —","Left —");
            primary.Foreground = Tint(main, now, onlyWeek ? Lilac : Blue);
            weekly.Visibility = !compact && both ? Visibility.Visible : Visibility.Collapsed;
            weekly.Text = both ? DurationLabel(week, true, true) + Ui.T("余 ","餘 "," ") + Percent(week) : "";
            weekly.Foreground = Tint(week, now, Lilac);
            string count = report == null || report.Loading ? "…" : report.Partial && report.All.Total == 0 ? "—" : Short(report.Today.Total);
            tokens.Text = (width < 920 ? "" : Ui.T("今日 ","今日 ","Today ")) + count + (width >= 1120 && !both ? " tokens" : "");
            AutomationProperties.SetName(this, "Codex " + primary.Text + (both ? Ui.T("，","，",", ") + weekly.Text : "") +
                Ui.F("，今日 {0} tokens","，今日 {0} tokens",", {0} tokens today",count));
        }

        void Next(int ms)
        {
            refresh.Stop();
            // Wake up at a reset or local midnight, without a per-second timer.
            DateTime now = DateTime.Now;
            double delay = Math.Min(ms, (now.Date.AddDays(1) - now).TotalMilliseconds + 75);
            if (report != null)
                foreach (var w in new[] { report.Limits.Short, report.Limits.Weekly })
                    if (Available(w, now)) delay = Math.Min(delay, (w.Reset - now).TotalMilliseconds + 75);
            refresh.Interval = TimeSpan.FromMilliseconds(Math.Max(200, delay));
            refresh.Start();
        }

        void Schedule(int ms)
        {
            hover.Stop();
            hover.Interval = TimeSpan.FromMilliseconds(ms);
            hover.Start();
        }

        internal void Close()
        {
            hover.Stop();
            popup.IsOpen = false;
            popup.Child = null;
        }

        void Open()
        {
            if (popup.IsOpen || !IsVisible) return;
            Summary();
            Draw();
            popup.PopupAnimation = SystemParameters.ClientAreaAnimation ? PopupAnimation.Fade : PopupAnimation.None;
            popup.IsOpen = true;
            if ((DateTime.UtcNow - updated).TotalSeconds > 3) Refresh();
            else if (!updating) Next(report != null && report.Loading ? 200 : 5000);
        }

        void Draw()
        {
            var container = popup.Child as Border;
            if (container == null)
            {
                container = new Border { Padding = new Thickness(12), Background = Brushes.Transparent };
                container.MouseEnter += delegate { hover.Stop(); };
                container.MouseLeave += delegate { Schedule(180); };
                popup.Child = container;
            }
            // Keep the same composition target while the counters update.
            var view = container.Child as Viewbox;
            var card = view == null ? null : view.Child as Border;
            if(card==null) {
                card=Flyout.Wrap(Details(report),16);
                view=new Viewbox { Child=card };
                container.Child=view;
            } else card.Child=Details(report);
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = card.DesiredSize;
            double scale = Math.Min(1, Math.Min((Display.Width - 26) / size.Width,
                (Display.Height * .75 - 26) / size.Height));
            view.Width = size.Width * scale;
            view.Height = size.Height * scale;
            popup.HorizontalOffset = (ActualWidth - size.Width * scale) / 2 - 12;
        }

        async void Refresh()
        {
            refresh.Stop();
            if (updating || !IsVisible) return;
            updating = true;
            try
            {
                var next = await Task.Run(() => { lock (reader) return reader.Read(); });
                // Reader reuses immutable reports. Quota-only changes also produce a new report.
                bool changed = report != next || updated.ToLocalTime().Date != DateTime.Today;
                report = next;
                updated = DateTime.UtcNow;
                if (changed || summaryWidth != Display.Width) Summary();
                if (popup.IsOpen && changed) Draw();
            }
            catch (Exception)
            {
                report = new TokenReport { Partial = true };
                Summary();
                if (popup.IsOpen) Draw();
            }
            finally
            {
                updating = false;
                if (IsVisible) Next(report != null && report.Loading ? 200 : popup.IsOpen ? 5000 : 30000);
            }
        }

        static string Short(long n)
        {
            if (n < 1000) return n.ToString(CultureInfo.InvariantCulture);
            double value = n;
            int i = 0;
            while (value >= 999.95 && i < 6) { value /= 1000; i++; }
            return value.ToString("0.#", CultureInfo.InvariantCulture) + " KMBTPE"[i];
        }
    }
}
