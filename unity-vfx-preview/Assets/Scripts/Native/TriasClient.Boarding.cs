using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Trias.Native
{
    public sealed partial class TriasClient
    {
        Texture2D orbitalPlate, ticketStock, homeShade;
        GUIStyle ticketArena, ticketAction, ticketMeta, boardingNav, boardingFocus;
        static readonly Color SignalOrange = new Color(1,.43f,.12f);
        bool missingOrbitalPlate;

        void LoadOrbitalPlate()
        {
            if (orbitalPlate != null || missingOrbitalPlate) return;
            string path = Path.Combine(Application.streamingAssetsPath,"departure-orbit.jpg");
            missingOrbitalPlate = !File.Exists(path);
            if (missingOrbitalPlate) return;
            var texture = new Texture2D(2,2,TextureFormat.RGB24,false) { name="Departure orbit",wrapMode=TextureWrapMode.Clamp };
            if (texture.LoadImage(File.ReadAllBytes(path),true)) orbitalPlate = texture;
            else { missingOrbitalPlate = true; Destroy(texture); }
        }

        void BoardingStyles()
        {
            if (ticketStock != null) return;
            ticketArena = Label(38,displayFont,PorcelainInk);
            ticketAction = Label(24,displayFont,PorcelainInk);
            ticketMeta = Label(15,textFont,PorcelainInk);
            boardingNav = Label(19,displayFont,Paper);
            boardingFocus = Label(19,displayFont,SignalOrange);
            // One transparent die-cut sheet with a detachable stub. The scene shows through the cuts.
            const int width=584, height=128, tear=399;
            ticketStock = new Texture2D(width,height,TextureFormat.RGBA32,false) {name="Die-cut deployment pass",wrapMode=TextureWrapMode.Clamp};
            var pixels = new Color32[width*height];
            for (int row=0;row<height;row++)
            for (int col=0;col<width;col++)
            {
                int edge = Mathf.Min(row,height-1-row);
                float seam = Mathf.Abs(col-tear);
                bool cut = col+edge<9 || width-1-col+edge<13 || seam*seam+edge*edge<45;
                bool perforation = seam < 1 && row%8 < 4;
                pixels[row*width+col] = cut || perforation ? Color.clear : col<tear ? Paper : SignalOrange;
            }
            ticketStock.SetPixels32(pixels);
            ticketStock.Apply(false,true);
            homeShade = new Texture2D(2,64,TextureFormat.RGBA32,false) {name="Departure lower scrim",wrapMode=TextureWrapMode.Clamp};
            for (int row=0;row<64;row++)
            {
                Color shade = new Color(.016f,.023f,.033f,.96f*(1-Mathf.SmoothStep(0,1,row/63f)));
                homeShade.SetPixel(0,row,shade);
                homeShade.SetPixel(1,row,shade);
            }
            homeShade.Apply(false,true);
        }

        void DrawDeparture(float x,float y,float w,float h)
        {
            BoardingStyles();
            GUI.DrawTexture(new Rect(0,h*.44f,w,h*.56f),homeShade);
            DrawFlightWordmark(x+4,y+32);
            int pilotIndex=Array.FindIndex(catalog.pilots,p=>p.id==selectedPilot);
            if (RackKey(new Rect(x+948,y+22,108,72),"pilot","Hangár",Mathf.Max(0,pilotIndex),false)) OpenStation(LobbyPage.Pilot);
            if (RackKey(new Rect(x+1064,y+22,118,72),"armory","Zbrojnice",4+inspectionIndex,false)) OpenStation(LobbyPage.Armory);

            var pass = new Rect(x,y+397,584,128);
            bool focus = pass.Contains(Event.current.mousePosition) || lobbyFocus=="deploy";
            GUI.DrawTexture(pass,ticketStock);
            hudText.Draw(new Rect(pass.x+21,pass.y+9,355,24),"VÝSADKOVÝ LÍSTEK",ticketMeta);
            var arena = Array.Find(catalog.maps,m=>m.id==selectedMap);
            hudText.Draw(new Rect(pass.x+20,pass.y+33,360,54),arena.label,ticketArena);
            Fill(new Rect(pass.x+21,pass.y+91,351,1),PorcelainInk);
            hudText.Draw(new Rect(pass.x+21,pass.y+96,355,25),Catalog.Find(catalog.modes,selectedMode).label+"   /   "+Catalog.Find(catalog.pilots,selectedPilot).label,ticketMeta);
            hudText.Draw(new Rect(pass.x+419,pass.y+10,155,24),"RYCHLÁ HRA",ticketMeta);
            hudText.Draw(new Rect(pass.x+417,pass.y+78,161,40),"Nasadit se",ticketAction);
            float arrow = pass.x+548+(focus ? 4 : 0);
            var tip = new Vector2(arrow,pass.y+49);
            Stroke(tip-new Vector2(63,0),tip,3,PorcelainInk);
            Stroke(tip-new Vector2(12,12),tip,3,PorcelainInk);
            Stroke(tip-new Vector2(12,-12),tip,3,PorcelainInk);
            if (focus) Fill(new Rect(pass.x+418,pass.y+116,144,3),PorcelainInk);
            if (LobbyButton("deploy",pass,null,false,true)) SubmitLobby();

            Link("quick",x,y+535,207,"Upravit rychlou hru",()=>OpenStation(LobbyPage.Quick));
            Link("create",x+220,y+535,176,"Vytvořit lobby",()=>OpenStation(LobbyPage.Create));
            Link("join",x+406,y+535,177,"Připojit se",()=>OpenStation(LobbyPage.Join));
            if (!string.IsNullOrEmpty(status)) hudText.Draw(new Rect(x,y+584,640,48),status,lobbyWrap);
            Fill(new Rect(x,y+636,1182,1),Subtle);
            Link("practice",x,y+640,184,"Výcvik pilota",StartPractice);
            Link("training",x+196,y+640,184,"Trénink offline",()=>{SaveLobby(false);SceneManager.LoadScene("Relay Station");});
            Link("settings",x+921,y+640,133,"Nastavení",()=>OpenStation(LobbyPage.Settings));
            Link("exit",x+1070,y+640,112,"Ukončit",()=>{SaveLobby(false);Application.Quit();});

            void Link(string id,float left,float top,float width,string label,Action action)
            {
                var box = new Rect(left,top,width,44);
                bool active = lobbyFocus==id || box.Contains(Event.current.mousePosition);
                if (id=="quick" || id=="create" || id=="join")
                {
                    KeyFace(box,active?Paper:Plate);
                    Vector2 hub=new Vector2(left+18,top+22);
                    Color ink=active?PorcelainInk:SignalOrange;
                    Stroke(hub-new Vector2(6,0),hub+new Vector2(6,0),2,ink);
                    if (id=="create") Stroke(hub-new Vector2(0,6),hub+new Vector2(0,6),2,ink);
                    else if (id=="join")
                    {
                        Stroke(hub+new Vector2(1,-5),hub+new Vector2(6,0),2,ink);
                        Stroke(hub+new Vector2(1,5),hub+new Vector2(6,0),2,ink);
                    }
                    else
                    {
                        Stroke(hub+new Vector2(-5,-5),hub+new Vector2(3,-5),2,ink);
                        Stroke(hub+new Vector2(-3,5),hub+new Vector2(6,5),2,ink);
                    }
                    hudText.Draw(new Rect(left+34,top,width-39,44),label,active?selectorNameInk:selectorName);
                }
                else hudText.Draw(box,label,active ? boardingFocus : boardingNav);
                if (active) Fill(new Rect(left,top+39,width-12,2),SignalOrange);
                if (LobbyButton(id,box,null,false,true)) action();
            }
        }

        // The open A and split R echo the three separated jaws on the launch aperture.
        static void DrawFlightWordmark(float x,float y)
        {
            var origin = new Vector2(x,y);
            void Bar(int x0,int y0,int x1,int y1) => Stroke(origin+new Vector2(x0,y0),origin+new Vector2(x1,y1),9,Paper);
            Bar(0,0,54,0); Bar(29,7,21,58);
            Bar(65,58,73,0); Bar(74,0,107,0); Bar(107,0,116,10); Bar(116,10,111,25);
            Bar(111,25,87,29); Bar(89,32,113,58); Bar(142,0,134,58);
            Bar(155,58,189,0); Bar(191,2,210,58);
            Bar(276,0,239,0); Bar(239,0,227,14); Bar(227,14,231,24); Bar(231,24,263,32);
            Bar(263,32,268,42); Bar(268,42,256,58); Bar(256,58,218,58);
            Stroke(origin+new Vector2(176,44),origin+new Vector2(193,44),6,SignalOrange);
        }
    }
}
