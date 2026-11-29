using UnityEngine;

namespace Trias.Native
{
    public sealed partial class TriasClient
    {
        // Profiles in a shared 64 x 32 engraving space. Empty space between parts is intentional.
        static readonly Vector2[][] EquipmentProfiles = {
            Profile(10,9, 20,4, 44,4, 54,12, 50,23, 38,28, 26,28, 14,22),
            Profile(6,12, 15,5, 48,5, 58,12, 55,25, 43,29, 20,29, 8,24),
            Profile(18,10, 38,3, 47,9, 43,25, 33,30, 21,25, 16,16),
            Profile(4,4, 25,10, 33,8, 59,3, 49,17, 38,27, 30,30, 16,22),
            Profile(3,14, 9,10, 17,12, 19,7, 36,7, 38,10, 52,10, 52,13, 60,13, 60,18, 37,18, 34,23, 27,23, 25,29, 18,28, 20,20, 12,18, 4,22),
            Profile(2,18, 15,12, 20,8, 55,8, 59,11, 59,21, 42,21, 39,23, 24,22, 19,28, 15,26, 16,20, 4,24),
            Profile(1,18, 15,14, 19,10, 25,10, 26,6, 34,6, 35,11, 60,10, 63,12, 62,15, 38,16, 34,20, 25,20, 19,27, 16,25, 18,19, 2,23),
            Profile(4,13, 16,10, 22,6, 36,6, 39,10, 57,7, 60,11, 46,15, 59,15, 58,19, 43,22, 26,20, 19,28, 15,26, 16,18, 5,19),
            Profile(2,16, 13,12, 19,8, 31,6, 37,10, 47,6, 59,9, 52,11, 44,12, 41,17, 48,20, 59,17, 54,23, 42,25, 32,21, 23,21, 18,28, 15,26, 17,20, 3,23)
        };
        static Vector2[] Profile(params int[] xy)
        {
            var points = new Vector2[xy.Length/2];
            for (int i=0;i<points.Length;i++) points[i]=new Vector2(xy[2*i],xy[2*i+1]);
            return points;
        }

        Texture2D profileStrip, ceramicKey;
        GUIStyle selectorName, selectorNameInk, instrumentTitle;
        void PrepareSelectors()
        {
            if (profileStrip != null) return;
            selectorName = Label(16,displayFont,Paper);
            selectorNameInk = Label(16,displayFont,PorcelainInk);
            instrumentTitle = Label(47,displayFont,Paper);
            ceramicKey = new Texture2D(128,64,TextureFormat.RGBA32,false) {wrapMode=TextureWrapMode.Clamp};
            for(int y=0;y<64;y++)
            for(int x=0;x<128;x++)
            {
                float edge=Mathf.Min(x+y-10,127-x+63-y-16);
                ceramicKey.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(edge+.5f)));
            }
            ceramicKey.Apply(false,true);
            int count=EquipmentProfiles.Length;
            profileStrip=new Texture2D(128*count,64,TextureFormat.RGBA32,false) {wrapMode=TextureWrapMode.Clamp};
            for(int k=0;k<count;k++)
            for(int y=0;y<64;y++)
            for(int x=0;x<128;x++)
            {
                float px=(x+.5f)*.5f, py=32-(y+.5f)*.5f;
                var p=EquipmentProfiles[k];
                bool inside=false;
                for(int a=0,b=p.Length-1;a<p.Length;b=a++)
                    if ((p[a].y>py)!=(p[b].y>py) && px<(p[b].x-p[a].x)*(py-p[a].y)/(p[b].y-p[a].y)+p[a].x) inside=!inside;
                bool opening=k switch {
                    0 => px>17 && px<46 && py>12 && py<16+(px-17)*.09f,
                    1 => py>12 && py<17 && ((px>14&&px<23)||(px>28&&px<37)||(px>42&&px<51)),
                    2 => px>31 && px<36 && py>8 && py<23,
                    3 => px>13 && px<51 && py>11+(.36f*(19-Mathf.Abs(px-32))) && py<15+(.36f*(19-Mathf.Abs(px-32))),
                    _ => false };
                profileStrip.SetPixel(128*k+x,y,new Color(1,1,1,inside&&!opening?1:0));
            }
            profileStrip.Apply(false,true);
        }

        void KeyFace(Rect r,Color tint)
        {
            PrepareSelectors();
            var old=GUI.color; GUI.color=tint;
            GUI.DrawTexture(r,ceramicKey);
            GUI.color=old;
        }

        void EquipmentMark(Rect r,int index,Color tint)
        {
            PrepareSelectors();
            var old=GUI.color; GUI.color=tint;
            float unit=1f/EquipmentProfiles.Length;
            GUI.DrawTextureWithTexCoords(r,profileStrip,new Rect(index*unit,0,unit,1));
            GUI.color=old;
        }

        bool RackKey(Rect box,string id,string label,int icon,bool selected)
        {
            bool focus=lobbyFocus==id || box.Contains(Event.current.mousePosition);
            float lift=selected?7:focus?3:0;
            var face=new Rect(box.x,box.y-lift,box.width,box.height);
            KeyFace(new Rect(box.x+2,box.y+5,box.width,box.height),PorcelainInk);
            KeyFace(face,selected?Paper:focus?new Color(.23f,.28f,.29f):new Color(.12f,.16f,.18f));
            float width=Mathf.Min(74,box.width-16);
            EquipmentMark(new Rect(face.center.x-width/2,face.y+7,width,width/2),icon,selected?PorcelainInk:Paper);
            hudText.Draw(new Rect(face.x+8,face.yMax-27,face.width-12,24),label,selected?selectorNameInk:selectorName);
            if (selected || focus) Fill(new Rect(face.x+8,face.yMax-3,face.width-20,3),SignalOrange);
            return LobbyButton(id,new Rect(box.x,box.y-7,box.width,box.height+12),null,false,true);
        }
    }
}
