using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace LumaDock
{
    internal sealed class Slot
    {
        public Pin App;
        public List<TaskItem> Windows = new List<TaskItem>();
        public ImageSource Icon;
        public int? TitleCount,Unread;
        public ImageSource NumberBadge;
        public double Center, Width, Rest, Zoom, Y, Side, Lift;
        double pressure,release;
        internal double Pressure {
            get {
                if(release==0)return pressure;
                double u=1-release/155;
                // Ease back through rest by less than half a percent of icon size.
                return pressure*u*u*(2.4*u-1.4);
            }
        }
        internal bool StepPress(double dt,bool held,bool dragging)
        {
            if(dragging){pressure=release=0;return false;}
            if(held){
                if(pressure==1 && release==0)return false;
                pressure=1-(1-Pressure)*Math.Exp(-dt/18);
                release=0;
                if(pressure<.992)return true;
                pressure=1;
            }else if(pressure!=0){
                release+=dt;
                if(release<155)return true;
                pressure=release=0;
            }
            return false;
        }
        public bool Fixed, Divider, Utility, Background;
        public bool Running { get { return Windows.Count>0 || Background; } }
        public Slot(Pin app, bool pinned,int size=48)
        {
            App = app; Fixed = pinned;
            Utility = app.Path.StartsWith("@");
            Icon = app.Path==SystemTools.RecycleBin ? BinArt.Get(EmptyBin.Full) :
                app.IsFolder ? FolderStack.DockIcon : Icons.Get(app,false,size);
        }
    }

    // All measurements are in WPF device-independent pixels. The bar and its hit tests
    // use the same animated positions, including at fractional display scales.
    internal sealed class Strip : FrameworkElement
    {
        public readonly List<Slot> Slots = new List<Slot>();
        public double Reveal=1, BaseSize=48, AvailableWidth=1600;
        public Rect Bar;
        public Point Pointer = new Point(-100,-100);
        public Slot Hover, Down, Drag, Bounce;
        public int Insertion=-1;
        public bool RemovePin, External, FolderDrop, FloatingDrag, BinDrop;
        bool moving,pressActive;
        double focus, amount, velocity;
        public string Hint;
        public readonly Dictionary<string,AppReminder> Reminders=new Dictionary<string,AppReminder>();
        int? chatUnread;
        internal int? ChatUnread
        {
            get {return chatUnread;}
            set {
                if(chatUnread==value)return;
                chatUnread=value;
                foreach(var s in Slots)if(!s.Utility)SetBadge(s,Pin.Key(s.App.Path));
            }
        }
        public double RestWidth;
        public const double Gap = 12;
        const double Pitch=1.21, Growth=.56, Rise=.235, Radius=3;
        internal double PlateHeight {get{return BaseSize+Math.Max(12,Math.Round(BaseSize*.35));}}
        double Corner {get{return Math.Min(BaseSize*.36+2,Bar.Height*.4);}}
        static readonly Pen Edge = new Pen(Glass.LiquidRim,.95);
        static readonly Pen Highlight=new Pen(Icons.Gradient("#2BFFFFFF","#01FFFFFF"),.8);
        static readonly Brush Reflection=new RadialGradientBrush(Icons.ColorOf("#36D1EEFF"),Icons.ColorOf("#00AAD6FF"));
        static readonly Brush Glint=new RadialGradientBrush(Colors.White,Icons.ColorOf("#00FFFFFF"));
        static Strip(){Edge.Freeze();Reflection.Freeze();Glint.Freeze();}
        static readonly Pen Divider = new Pen(Icons.Gradient("#2CFFFFFF","#67FFFFFF"),1);
        static readonly Brush Marker=Icons.B("#FFF8FBFF"), Selection=Icons.B("#43F3F9FF");
        static readonly Pen MarkerEdge=new Pen(Icons.B("#68061221"),.7);
        static readonly Pen BadgeEdge=new Pen(Icons.B("#EDFFFFFF"),1.25);
        static readonly Brush Badge=Icons.B("#FFFF3B37");
        static readonly Brush Line=Icons.Gradient("#EDFFFFFF","#C188D6FF");
        static readonly Brush Glow=Icons.B("#171697FA");
        static readonly Brush LabelBg=Icons.B("#ED182139");
        static readonly Typeface Face=new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"), FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        FormattedText label;
        readonly ScaleTransform revealScale=new ScaleTransform();
        readonly Frost frost;
        public Strip()
        {
            frost=new Frost(this);
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        }
        internal Slot Bin { get { return Slots[Slots.Count-1]; } }
        internal void RefreshBin()
        {
            if(Slots.Count==0)return;
            Bin.Icon=BinArt.Get(EmptyBin.Full);
            InvalidateVisual();
        }

        internal void UpdateBadges(List<TaskItem> windows)
        {
            foreach(var s in Slots) {
                if(s.Utility)continue;
                string key=Pin.Key(s.App.Path);
                s.TitleCount=BadgeCount.ForApp(key,windows);
                SetBadge(s,key);
            }
        }
        void SetBadge(Slot s,string key)
        {
            bool chat=key.EndsWith(@"\weixin.exe",StringComparison.Ordinal) ||
                      key.EndsWith(@"\wechat.exe",StringComparison.Ordinal);
            int? count=chat && s.Running ? chatUnread ?? s.TitleCount : s.TitleCount;
            if(s.Unread==count)return;
            s.Unread=count;
            s.NumberBadge=count>0 ? CreateNumberBadge(count.Value) : null;
            InvalidateVisual();
        }
        // Retain one vector label per visible count. Magnifying the Dock only
        // changes the drawing rectangle, not text layout or badge geometry.
        static DrawingImage CreateNumberBadge(int count)
        {
            var label=Text(count.ToString(CultureInfo.InvariantCulture),12);
            double width=Math.Max(19,label.Width+9);
            var group=new DrawingGroup();
            using(var dc=group.Open()) {
                dc.DrawRoundedRectangle(Badge,BadgeEdge,new Rect(0,0,width,19),9.5,9.5);
                dc.DrawText(label,new Point((width-label.Width)*.5,(19-label.Height)*.5-.4));
            }
            var image=new DrawingImage(group);
            image.Freeze();
            return image;
        }

        public void Populate(List<Pin> pins, List<TaskItem> windows, int size, ISet<string> background=null)
        {
            var apps = new List<Slot>();
            apps.Add(new Slot(new Pin(Ui.T("开始","開始","Start"),"@start"),false,size));
            foreach(var pin in pins) if(!pin.IsFolder)apps.Add(new Slot(pin,true,size));
            int pinned=apps.Count;
            foreach(var task in windows) {
                string path=Pin.Key(task.Path);
                string id=(task.AppId??"").ToLowerInvariant();
                Predicate<Pin> corresponds=p=>Pin.Key(p.Path)==path || (id!="" && Pin.Key(p.Path)==id);
                var matched=apps.Find(s=>corresponds(s.App));
                if(matched==null) {
                    var old=Slots.Find(s=>!s.Fixed && corresponds(s.App));
                    Pin run = old!=null ? old.App : Pin.Running(task) ?? new Pin(task.Name,task.Path);
                    matched=new Slot(run,false,size);
                    apps.Add(matched);
                }
                matched.Windows.Add(task);
            }
            if(background!=null) {
                foreach(var slot in Slots) {
                    if(slot.Utility)continue;
                    string key=Pin.Key(slot.App.Path);
                    if(background.Contains(key) && !apps.Any(a=>Pin.Key(a.App.Path)==key))
                        apps.Add(new Slot(slot.App,false,size));
                }
                foreach(var slot in apps)
                    slot.Background=!slot.Utility && background.Contains(Pin.Key(slot.App.Path));
            }
            // Keep running apps in place when the foreground window changes.
            var live=apps.Skip(pinned).OrderBy(s=>{
                int n=Slots.FindIndex(u=>u.App.Path==s.App.Path);
                return n<0 ? Int32.MaxValue : n;
            }).ToList();
            apps.RemoveRange(pinned,live.Count);
            if(live.Count>0) live[0].Divider=true;
            apps.AddRange(live);
            if(apps.Count>1) apps[1].Divider=true;
            apps.Add(new Slot(new Pin(Ui.T("应用库","應用程式庫","Apps"),"@apps"),false,size){Divider=true});
            bool firstFolder=true;
            foreach(var pin in pins)if(pin.IsFolder) {
                apps.Add(new Slot(pin,true){Divider=firstFolder});
                firstFolder=false;
            }
            // Folders and the bin share the trailing section.
            apps.Add(new Slot(new Pin(SystemTools.Name(SystemTools.RecycleBin),SystemTools.RecycleBin),false){Divider=firstFolder});
            BaseSize=Math.Min(size,AvailableWidth/(Pitch*apps.Count+.55+.27*apps.Count(s=>s.Divider)+Growth*Radius));
            BaseSize=Math.Max(8,BaseSize);
            Slots.Clear();
            Slots.AddRange(apps);
            Hover=null; Hint=null;
            // Anchors stay in the unmagnified coordinate system. Separators
            // take real space but do not add a phantom icon to the wave.
            double x=BaseSize*.275;
            foreach(var slot in apps) {
                if(slot.Divider)x+=BaseSize*.27;
                slot.Rest=x+BaseSize*Pitch*.5;
                x+=BaseSize*Pitch;
            }
            RestWidth=x+BaseSize*.275;
            foreach(var slot in apps)slot.Rest-=RestWidth*.5;
            Place();
        }

        public bool OnPlate(Point point)
        {
            if(!Bar.Contains(point))return false;
            double r=Corner;
            double x=Math.Max(0,r-Math.Min(point.X-Bar.Left,Bar.Right-point.X));
            double y=Math.Max(0,r-Math.Min(point.Y-Bar.Top,Bar.Bottom-point.Y));
            return x*x+y*y<=r*r;
        }
        public Slot Hit(Point point)
        {
            if(Reveal<.68 || (point.Y>=Bar.Top && !OnPlate(point))) return null;
            foreach(var s in Slots)
                if(point.X>=s.Center-s.Width*.5 && point.X<s.Center+s.Width*.5 &&
                    point.Y>=Math.Min(Bar.Top,s.Y) && point.Y<=Bar.Bottom) return s;
            return null;
        }
        public int IndexAt(double x)
        {
            bool folder=Drag!=null?Drag.App.IsFolder:FolderDrop;
            int index=0;
            foreach(var s in Slots)
                if(s.Fixed && s!=Drag && (s.App.IsFolder==folder?s.Center<x:folder))index++;
            return index;
        }
        double InsertionX()
        {
            // The saved order is pinned apps followed by folders, without the dragged pin.
            bool folder=Drag!=null?Drag.App.IsFolder:FolderDrop;
            int at=Insertion;
            var last=Slots[0];
            foreach(var s in Slots) {
                if(folder && s.App.Path=="@apps")last=s;
                if(!s.Fixed || s==Drag)continue;
                if(s.App.IsFolder==folder) {
                    if(at==0)return s.Center-s.Width/2;
                    last=s;
                }
                at--;
            }
            return last.Center+last.Width/2;
        }

        public bool ArrangeIcons(double dt,bool magnify)
        {
            if(Slots.Count==0)return false;
            bool tracking=false;
            if(magnify) {
                double aim=Pointer.X-Width*.5;
                double margin=BaseSize*Growth*.5;
                aim=Math.Max(Slots[0].Rest-margin,Math.Min(Slots[Slots.Count-1].Rest+margin,aim));
                // Keep one continuous focus. A fast reversal must never leave
                // the highest icon on the other side of the Dock.
                double lag=amount==0 ? 0 : (focus-aim)*Math.Exp(-dt/13);
                double limit=BaseSize*.105;
                focus=aim+lag*limit/(limit+Math.Abs(lag));
                tracking=Math.Abs(focus-aim)>.04;
                if(!tracking)focus=aim;
            }
            // Exact critically damped response in milliseconds. Only the
            // amplitude has inertia, so no second crest trails the pointer.
            double target=magnify ? 1 : 0;
            double rate=magnify ? .047 : .033;
            double diff=amount-target;
            double v=velocity+rate*diff, fall=Math.Exp(-rate*dt);
            amount=target+(diff+v*dt)*fall;
            velocity=(velocity-rate*v*dt)*fall;
            moving=tracking || Math.Abs(amount-target)>.001 || Math.Abs(velocity)>.0001;
            if(!moving) {amount=target;velocity=0;}
            bool pressing=false;
            if(pressActive || Down!=null) {
                foreach(var s in Slots)pressing|=s.StepPress(dt,s==Down,s==Drag);
                pressActive=pressing || Down!=null;
            }
            Place();
            return moving || pressing;
        }

        // Near each end the wave has fewer neighbours on one side. Account for
        // the missing cosine weights (.75 + .25, then .25) when interpolating
        // the cursor between peaks, without feeding animated positions back in.
        double Peak(int i)
        {
            int right=Slots.Count-1-i;
            double missing=(right==0 ? 1 : right==1 ? .25 : 0)-(i==0 ? 1 : i==1 ? .25 : 0);
            return Slots[i].Rest+missing*amount*BaseSize*Growth*.5;
        }

        public void Place()
        {
            // Map physical pointer position to a fractional slot index. A
            // cosine over three pitches sums to a constant between interior
            // icons, even when the pointer crosses a separator.
            double index=0;
            if(amount>0) {
                int k=0;
                while(k+1<Slots.Count && Peak(k+1)<focus)k++;
                index=k;
                if(k+1<Slots.Count){
                    double a=Peak(k);
                    double t=Math.Max(0,(focus-a)/(Peak(k+1)-a));
                    // Keep the outside icons fully reachable from their rest
                    // centres too. Taper the extra attraction off at the joint.
                    if(k==0)t-=.12*t*(1-t)*(1-t);
                    else if(k==Slots.Count-2)t+=.12*t*t*(1-t);
                    index+=t;
                }
            }
            double extra=0;
            for(int i=0;i<Slots.Count;i++) {
                double distance=Math.Abs(i-index);
                double z=amount<=0 || distance>=Radius ? 0 : amount*(.5+.5*Math.Cos(distance*Math.PI/Radius));
                Slots[i].Zoom=z;
                extra+=z;
            }
            if(Math.Abs(extra-Radius*amount)<.000001)extra=Radius*amount;
            extra*=BaseSize*Growth;
            double scale=extra>0 ? Math.Max(0,Math.Min(1,(AvailableWidth-RestWidth)/extra)) : 1;
            double total=RestWidth+extra*scale;
            double center=Width/2, floor=Height-Gap;
            double height=PlateHeight;
            double barWidth=98+(total-98)*Reveal;
            double barHeight=4+(height-4)*Reveal;
            Bar=new Rect(center-barWidth/2, floor-barHeight, barWidth, barHeight);
            double x=center-total/2+BaseSize*.275;
            foreach(var s in Slots) {
                if(s.Divider) x+=BaseSize*.27;
                double zoom=s.Zoom*scale;
                s.Width=BaseSize*(Pitch+Growth*zoom);
                s.Center=x+s.Width/2;
                s.Side=BaseSize*(1+Growth*zoom);
                // Lift the icon and badge together; launch bounce is additive.
                s.Y=floor-(height-BaseSize)*.55-s.Side-BaseSize*Rise*zoom-s.Lift+height*(1-Reveal);
                x+=s.Width;
            }
            InvalidateVisual();
        }

        static void DrawIcon(DrawingContext dc,Slot slot,double cx,double top,double side)
        {
            double pad=slot.App.IsFolder?0:side/16;
            dc.DrawImage(slot.Icon,new Rect(cx-side*.5-pad,top-pad*.5,side+2*pad,side+2*pad));
        }
        static FormattedText Text(string value,double size){
            return new FormattedText(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,Face,size,Brushes.White,1);
        }
        void DrawHint(DrawingContext dc,string text,double x,double bottom)
        {
            if(label==null || label.Text!=text) {
                label=Text(text,13); label.MaxTextWidth=270;
                label.MaxLineCount=1; label.Trimming=TextTrimming.CharacterEllipsis;
            }
            double w=label.Width+24;
            x=Math.Max(w/2+2,Math.Min(Width-w/2-2,x));
            bottom=Math.Max(32,bottom);
            var area=new Rect(x-w/2,bottom-31,w,31);
            Glass.Shadow(dc,area,9,1);
            dc.DrawRoundedRectangle(LabelBg,Edge,area,9,9);
            dc.DrawText(label,new Point(area.Left+12,area.Top+(31-label.Height)/2-1));
        }
        void DrawReflection(DrawingContext dc,double radius)
        {
            // The icon wave already tracks the pointer and comes to rest.
            // Reuse it for the light, including its easing on exit. Near the
            // ends, shorten the highlight before it reaches a rounded corner.
            if(amount<.02 || Reveal<.99 || Bar.Height<12)return;
            double x=Width*.5+focus;
            double room=Math.Min(x-Bar.Left,Bar.Right-x)-1;
            if(room<=radius)return;
            double span=Math.Min(Bar.Height*1.45,room)*amount;
            dc.DrawEllipse(Reflection,null,new Point(x,Bar.Bottom-Bar.Height*.46),span,Bar.Height*.44*amount);
            double ray=Math.Min(Bar.Height,room-radius)*amount;
            dc.DrawEllipse(Glint,null,new Point(x,Bar.Top+.65),ray,.95*amount);
            dc.DrawEllipse(Glint,null,new Point(x,Bar.Bottom-1.45),ray*.64,.75*amount);
        }
        protected override void OnRender(DrawingContext dc)
        {
            if (Slots.Count==0) return;
            if(Reveal<.99) {
                dc.PushOpacity(1-Reveal);
                double w=98, y=Height-Gap-4;
                for(int n=1;n<=5;n++)
                    dc.DrawRoundedRectangle(Glow,null,new Rect((Width-w)/2-2*n,y-n*1.5,w+4*n,4+3*n),n*2+2,n*2+2);
                dc.DrawRoundedRectangle(Line,null,new Rect((Width-w)/2,y,w,4),2,2);
                dc.Pop();
            }
            double rad=Corner;
            frost.Fit(Bar,rad,Reveal,moving || (Reveal>0 && Reveal<1));
            if(Reveal<.015) return;
            if(Reveal<1)dc.PushOpacity(Reveal);
            Glass.Shadow(dc,Bar,rad,.85);
            dc.DrawRoundedRectangle(frost.Active?Glass.FrostedDock:Glass.DockTint,Edge,Bar,rad,rad);
            Glass.InnerEdge(dc,Bar,rad);
            DrawReflection(dc,rad);
            if(Reveal<1) {
                revealScale.CenterX=Width/2;revealScale.CenterY=Height-Gap;
                revealScale.ScaleX=revealScale.ScaleY=Reveal;
                dc.PushTransform(revealScale);
            }

            bool binTarget=BinDrop || (Drag!=null && Hit(Pointer)==Bin);
            foreach(var s in Slots) {
                if(s.Divider) {
                    double x=Math.Round(s.Center-s.Width/2-BaseSize*.135)+.5;
                    dc.DrawLine(Divider,new Point(x,Bar.Top+Bar.Height*.24),new Point(x,Bar.Top+Bar.Height*.76));
                }
                if(s==Drag) {
                    dc.DrawRoundedRectangle(Selection,null,new Rect(s.Center-BaseSize/2,s.Y,BaseSize,BaseSize),10,10);
                    continue;
                }
                double side=s.Side*(1-.065*s.Pressure);
                double top=s.Y+(s.Side-side)*.7;
                if(s==Bin) {
                    if(binTarget) {
                        var area=new Rect(s.Center-side*.59,s.Y-side*.09,side*1.18,side*1.18);
                        dc.DrawRoundedRectangle(Selection,Highlight,area,side*.26,side*.26);
                    }
                    dc.DrawImage(s.Icon,new Rect(s.Center-side/2,top,side,side));
                    continue;
                }
                DrawIcon(dc,s,s.Center,top,side);
                if(s.NumberBadge!=null) {
                    var badge=s.NumberBadge;
                    double scale=Math.Min(side/badge.Width,Math.Min(1.22,Math.Max(.85,side/48)));
                    double w=badge.Width*scale,h=badge.Height*scale;
                    dc.DrawImage(badge,new Rect(s.Center+side*.5+Math.Min(BaseSize*.1,h*.24)-w,
                        top-h*.31,w,h));
                } else if(s.Unread==null && Reminders.Count>0 && Reminders.ContainsKey(Pin.Key(s.App.Path))) {
                    double r=Math.Max(4.5,side*.116);
                    dc.DrawEllipse(Badge,BadgeEdge,new Point(s.Center+side*.416,top+side*.085),r,r);
                }
                if(s.Running){
                    double radius=Math.Max(1.45,Math.Min(2.1,BaseSize*.044));
                    dc.DrawEllipse(Marker,MarkerEdge,new Point(Math.Round(s.Center),Bar.Bottom-Math.Max(3.6,BaseSize*.095)),radius,radius);
                }

            }
            double cue=binTarget?Bin.Center:Insertion>=0?InsertionX():Drag!=null?Drag.Center:Width/2;
            if(Insertion>=0 && !RemovePin && Bar.Height>26)
                dc.DrawRoundedRectangle(Line,null,new Rect(cue-1.5,Bar.Top+13,3,Bar.Height-26),1.5,1.5);
            if(Reveal<1)dc.Pop();
            if(Drag!=null) {
                if(!FloatingDrag)DrawIcon(dc,Drag,Pointer.X,Math.Max(3,Pointer.Y-BaseSize*.75),BaseSize);
                DrawHint(dc,RemovePin?Ui.T("松手取消固定","放開以取消釘選","Release to Unpin"):Ui.T("松手调整位置","放開以調整位置","Release to Move"),cue,Bar.Top-10);
            } else if(BinDrop) DrawHint(dc,Ui.T("松手移到回收站…","放開以移到資源回收筒…","Release to Recycle…"),cue,Bar.Top-10);
            else if(External) DrawHint(dc,Ui.T("松手固定","放開以釘選","Release to Pin"),cue,Bar.Top-10);
            else if(Hover!=null && Hint!=null) DrawHint(dc,Hint,Hover.Center,Math.Min(Bar.Top,Hover.Y)-10);
            if(Reveal<1)dc.Pop();
        }
    }
}

