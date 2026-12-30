using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using Condition=System.Windows.Automation.Condition;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaDock
{
    internal static class ChatAvatar
    {
        // Ask UIA to match exact labels in the provider. Never fetch a child's
        // accessible name or the row's chat text here.
        static Condition Match(AutomationProperty property,params string[] labels)
        {
            return new OrCondition(Array.ConvertAll(labels,s=>(Condition)new PropertyCondition(
                property,s,PropertyConditionFlags.IgnoreCase)));
        }
        static readonly Condition Image=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Image);
        static readonly Condition Avatar=new AndCondition(
            new OrCondition(Image,
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Custom),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Group),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Pane),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Hyperlink)),
            new OrCondition(
                Match(AutomationElement.NameProperty,"头像","頭像","Avatar"),
                Match(AutomationElement.AutomationIdProperty,"头像","頭像","avatar",
                    "avatarImage","avatar_image","avatarView","avatar_view","avatarButton","avatar_button",
                    "avatarIcon","avatar_icon","avatarLabel","avatar_label","headImg","head_img",
                    "headImage","head_image","userAvatar","user_avatar","contactAvatar","contact_avatar",
                    "sessionAvatar","session_avatar","senderAvatar","sender_avatar","chatAvatar","chat_avatar")));
        static readonly Condition Unlabelled=new AndCondition(Image,
            new PropertyCondition(AutomationElement.NameProperty,""),
            new PropertyCondition(AutomationElement.AutomationIdProperty,""));

        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr w);
        [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr w,ref XY p);
        [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr w,out Tasks.RectI r);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr w,out Tasks.RectI r);
        [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr w,int cmd);
        [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr w,int attr,out int value,int size);
        [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr w);
        [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr w,IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleBitmap(IntPtr dc,int width,int height);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,uint rop);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        struct XY { public int X,Y; }
        static bool Clear(IntPtr window,Rect bounds)
        {
            int cloaked;
            if(!IsWindowVisible(window) || IsIconic(window) ||
                DwmGetWindowAttribute(window,14,out cloaked,4)!=0 || cloaked!=0)return false;
            var other=window;
            for(int i=0;i<512;i++) {
                other=GetWindow(other,3);
                if(other==IntPtr.Zero)return true;
                Tasks.RectI r;
                if(!IsWindowVisible(other))continue;
                if(!GetWindowRect(other,out r))return false;
                if(r.Right>bounds.Left && r.Left<bounds.Right && r.Top<bounds.Bottom && r.Bottom>bounds.Top &&
                    (DwmGetWindowAttribute(other,14,out cloaked,4)!=0 || cloaked==0))return false;
            }
            return false;
        }
        static bool InWindow(TaskItem owner,AutomationElement element)
        {
            for(int i=0;i<24 && element!=null;i++) {
                if(element.Current.ProcessId!=owner.ProcessId)return false;
                if(element.Current.NativeWindowHandle==unchecked((int)owner.Handle.ToInt64()))return true;
                element=TreeWalker.RawViewWalker.GetParent(element);
            }
            return false;
        }

        internal static bool Session(string id,string expected)
        {
            const string prefix="session_item_";
            return id!=null && id.Length>prefix.Length && id.StartsWith(prefix,StringComparison.Ordinal) &&
                (expected==null || id==expected);
        }

        // Only an unambiguous, leading, vertically centred Image on a session
        // row can stand in for a missing label.
        internal static bool Fits(Rect parent,Rect box,bool labelled)
        {
            if(box.IsEmpty || box.Width<18 || box.Width>144 || Math.Abs(box.Width-box.Height)>2 ||
                !parent.Contains(box) || box.Left-parent.Left>box.Width)return false;
            return labelled || (box.Width>=24 && parent.Width>=2.5*box.Width &&
                box.Height>=0.45*parent.Height && box.Height<=0.96*parent.Height &&
                Math.Abs(box.Top-parent.Top+(box.Height-parent.Height)/2)<=0.13*parent.Height);
        }

        internal static ImageSource Read(TaskItem owner,AutomationElement row,string expectedId=null)
        {
            if(row==null || !Tasks.Weixin(owner) || owner.ProcessId==0 || !Tasks.Alive(owner))return null;
            try {
                if(!IsWindowVisible(owner.Handle) || IsIconic(owner.Handle) ||
                    row.Current.IsOffscreen || !InWindow(owner,row))return null;
                string id=row.Current.AutomationId;
                if(!Session(id,expectedId))return null;
                var parent=row.Current.BoundingRectangle;
                var matches=row.FindAll(TreeScope.Descendants,Avatar);
                bool labelled=matches.Count>0;
                if(!labelled)matches=row.FindAll(TreeScope.Descendants,Unlabelled);
                AutomationElement img=null;
                Rect box=Rect.Empty;
                foreach(AutomationElement e in matches) {
                    if(e.Current.ProcessId!=owner.ProcessId)return null;
                    if(e.Current.IsOffscreen)continue;
                    var bounds=e.Current.BoundingRectangle;
                    if(!Fits(parent,bounds,labelled))continue;
                    if(img!=null && (box!=bounds || !labelled))return null;
                    img=e;box=bounds;
                }
                if(img==null || !ImageOnly(img) || row.Current.AutomationId!=id ||
                   img.Current.BoundingRectangle!=box || row.Current.BoundingRectangle!=parent)return null;
                var source=Capture(owner,box);
                if(source==null || img.Current.IsOffscreen || row.Current.IsOffscreen ||
                   img.Current.BoundingRectangle!=box || row.Current.BoundingRectangle!=parent ||
                   row.Current.AutomationId!=id || !InWindow(owner,img))return null;
                return source;
            } catch(ElementNotAvailableException){return null;}
              catch(InvalidOperationException){return null;}
              catch(COMException){return null;}
        }

        static bool ImageOnly(AutomationElement element)
        {
            return element.FindFirst(TreeScope.Descendants,new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document)))==null;
        }

        static ImageSource Capture(TaskItem owner,Rect box)
        {
            var window=owner.Handle;
            if(!Clear(window,box))return null;
            var origin=new XY();
            Tasks.RectI area;
            if(!ClientToScreen(window,ref origin) || !GetClientRect(window,out area))return null;
            int x=(int)Math.Ceiling(box.Left)-origin.X,y=(int)Math.Ceiling(box.Top)-origin.Y;
            int n=(int)Math.Floor(Math.Min(box.Width,box.Height))-1;
            if(x<0 || y<0 || x+n>area.Right || y+n>area.Bottom || !Tasks.Alive(owner))return null;
            var dc=GetDC(window);
            if(dc==IntPtr.Zero)return null;
            var mem=CreateCompatibleDC(dc);
            var bmp=CreateCompatibleBitmap(dc,n,n);
            try {
                if(mem==IntPtr.Zero || bmp==IntPtr.Zero)return null;
                var old=SelectObject(mem,bmp);
                if(old==IntPtr.Zero || old==new IntPtr(-1))return null;
                bool ok=BitBlt(mem,0,0,n,n,dc,x,y,0x00CC0020);
                SelectObject(mem,old);
                var after=new XY();
                if(!ok || !Tasks.Alive(owner) || !ClientToScreen(window,ref after) ||
                    origin.X!=after.X || origin.Y!=after.Y || !Clear(window,box))return null;
                var source=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();return source;
            } finally {
                if(bmp!=IntPtr.Zero)DeleteObject(bmp);
                if(mem!=IntPtr.Zero)DeleteDC(mem);
                ReleaseDC(window,dc);
            }
        }
    }
}
