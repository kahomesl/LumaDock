using System;
using System.Windows;

namespace LumaDock
{
    // Pure synthetic session identifiers and UIA rectangles. No window access.
    static class ChatAvatarTests
    {
        static void Check(bool ok,string test)
        {
            if(!ok)throw new Exception(test);
            Console.WriteLine("Pass "+test);
        }

        [STAThread]static void Main()
        {
            Check(ChatAvatar.Read(null,null)==null,"missing owner and row");
            Check(ChatAvatar.Session("session_item_a","session_item_a"),"current session");
            Check(!ChatAvatar.Session("session_item_b","session_item_a"),"recycled row");
            Check(!ChatAvatar.Session("session_item_",null) && !ChatAvatar.Session("chat_item_a",null),"wrong scope");

            var row=new Rect(-830,100,320,64);
            Check(ChatAvatar.Fits(row,new Rect(-818,110,44,44),false),"unlabelled leading image");
            Check(ChatAvatar.Fits(row,new Rect(-818,108,48,47),true),"labelled avatar with rounding");
            Check(!ChatAvatar.Fits(row,new Rect(-818,123,18,18),false),"badge");
            Check(!ChatAvatar.Fits(row,new Rect(-656,110,44,44),false),"message thumbnail");
            Check(!ChatAvatar.Fits(row,new Rect(-818,100,32,32),false),"off-centre square");
            Check(!ChatAvatar.Fits(row,new Rect(-818,118,48,26),true),"non-square control");
            Check(!ChatAvatar.Fits(row,new Rect(-836,110,44,44),true),"partially clipped");
            Check(!ChatAvatar.Fits(row,Rect.Empty,true),"missing bounds");
            Check(ChatAvatar.Fits(new Rect(420,640,640,128),new Rect(444,660,88,88),false),"scaled image");
        }
    }
}
