using System.Collections.Generic;
using UnityEngine;

namespace Trias.Native
{
    public sealed partial class TriasClient
    {
        static readonly Color Plate = new Color(.065f,.083f,.088f,.96f);
        static readonly Color PorcelainInk = new Color(.09f,.11f,.11f);
        static readonly Color Paper = new Color(.89f,.875f,.81f);
        GUIStyle manifestInk, manifestSmallInk, manifestTitle;
        bool LowCostHangar => visualEffects <= .01f && lobbyPage != LobbyPage.Pilot && lobbyPage != LobbyPage.Armory;
        readonly Dictionary<string,(Transform Root, WeaponHandling Handling)> inspectionRack = new();

        float serviceStarted = float.NegativeInfinity;
        int roomCapacity;
        JoinCommand pendingDeployment;
        int hangarFaction, inspectionIndex;
        bool helmet;
        float inspectionYaw, frameStarted;
        LobbyPage? framedPage;

        Vector3 frameOrigin;
        float frameOriginFov;


        static string StationName(LobbyPage page) => page switch
        {
            LobbyPage.Home => "TRIAS", LobbyPage.Quick => "Rychlá hra",
            LobbyPage.Create => "Příprava operace", LobbyPage.Join => "Spojení",
            LobbyPage.Pilot => "Hangár", LobbyPage.Armory => "Zbrojnice",
            _ => "Nastavení"
        };

        void SetStation(LobbyPage page)
        {
            lobbyPage = page;
            lobbyFocus = keyboardButton = lobbyHover = null;
            GUI.FocusControl(null);
        }

        void OpenStation(LobbyPage page)
        {
            if (page == LobbyPage.Settings) returnToPage = lobbyPage;
            if (page == LobbyPage.Create) roomCode = NewRoomCode();
            if (page == LobbyPage.Join) roomCode = PlayerPrefs.GetString("trias.room","");
            SetStation(page);
            status = null;
            effects.InterfaceTone(page == LobbyPage.Home ? "back" : "navigate");
        }

        void DrawManifest(float x,float y,float width)
        {
            manifestSmallInk ??= Label(15,textFont,PorcelainInk);
            manifestTitle ??= Label(44,displayFont,PorcelainInk);
            PrepareSelectors();
            Fill(new Rect(x,y+8,width,628),Plate);
            Fill(new Rect(x+6,y,width-6,91),Paper);
            Fill(new Rect(x,y+8,3,83),Amber);
            if (lobbyPage == LobbyPage.Home)
                DrawInsignia(new Vector2(x+51,y+45),26,PorcelainInk);
            else if (LobbyButton("home",new Rect(x+18,y+23,82,43),"Zpět",false))
            {
                if (lobbyPage == LobbyPage.Settings) CloseLobbySettings();
                else OpenStation(LobbyPage.Home);
            }
            float inset = lobbyPage == LobbyPage.Home ? 95 : 116;
            hudText.Draw(new Rect(x+inset,y+4,width-inset-12,82),StationName(lobbyPage),manifestTitle);
        }

        bool ManifestButton(Rect box,string label,bool selected)
        {
            bool hover = GUI.enabled && box.Contains(Event.current.mousePosition);
            manifestInk ??= Label(17,displayFont,PorcelainInk);
            KeyFace(box,selected ? Paper : hover ? new Color(.23f,.27f,.27f) : new Color(.12f,.15f,.16f));
            Fill(new Rect(box.x+box.width*.09f,box.yMax-2,box.width*.81f,1),selected ? Amber : Subtle);
            if (selected) Fill(new Rect(box.x+6,box.center.y-5,3,10),Amber);
            if (label != null) hudText.Draw(new Rect(box.x+11,box.y,box.width-18,box.height),label,selected ? manifestInk : section);
            if (!GUI.enabled) Fill(box,new Color(.07f,.08f,.08f,.52f));
            return GUI.Button(box,GUIContent.none,GUIStyle.none);
        }

        void FrameHangar(float now)
        {

            bool opening = lobbyPage == LobbyPage.Home;
            float depth = opening ? 3.8f : 3.15f;
            float fov = opening ? 39 : 40;
            float height = opening ? .69f : .90f;
            // Keep the cradle at a fixed offset in the same 1280 x 720 space as IMGUI.
            float scale = Mathf.Min(Screen.width/1280f,Screen.height/720f);
            float horizontal = 2*depth*Mathf.Tan(fov*Mathf.Deg2Rad*.5f)*scale/Screen.height;
            float offset = opening ? 220 : 430;
            Vector3 target = new Vector3(-1.15f+horizontal*offset,height+.12f,depth);
            float pitch = opening ? -4 : 2;
            if (opening)
            {
                float arrival = 1-Mathf.SmoothStep(0,1,(now-hangarStart)/1.4f);
                target += new Vector3(.14f,.05f,.42f)*arrival*cameraMotion;
            }
            if (framedPage != lobbyPage)
            {
                frameStarted = framedPage.HasValue ? now : now-1;
                frameOrigin = view.transform.position;
                frameOriginFov = view.fieldOfView;
                framedPage = lobbyPage;

            }
            float t = cameraMotion <= .01f ? 1 : Mathf.SmoothStep(0,1,(now-frameStarted)/.18f);
            view.transform.SetPositionAndRotation(Vector3.Lerp(frameOrigin,target,t),Quaternion.Euler(pitch,180,0));
            view.fieldOfView = Mathf.Lerp(frameOriginFov,fov,t);
        }

        void DrawRoomManifest(float x,float y)
        {
            Fill(new Rect(x,y,316,477),Plate);
            manifestInk ??= Label(17,displayFont,PorcelainInk);
            Fill(new Rect(x+4,y,312,46),Paper);
            hudText.Draw(new Rect(x+16,y,284,46),room,manifestInk);
            hudText.Draw(new Rect(x+16,y+57,284,28),world.Spec.label,section);
            hudText.Draw(new Rect(x+16,y+88,284,24),Catalog.Find(catalog.modes,mode)?.label,caption);
            int seats = 0, bots = 0;
            foreach (var pilot in state["players"].Items)
            {
                if (pilot[31].Text != null) continue;
                bool bot = (pilot[2].Int & 1) != 0;
                if (bot) bots++;
                hudText.Draw(new Rect(x+17,y+158+seats*25,207,24),pilot[1].Text,section);
                hudText.Draw(new Rect(x+232,y+158+seats*25,69,24),bot ? "Bot" : "Pilot",caption);
                seats++;
            }
            hudText.Draw(new Rect(x+16,y+120,285,25),$"Piloti {seats-bots}/{roomCapacity}   /   Boti {bots}   /   Volno {Mathf.Max(0,roomCapacity-seats+bots)}",caption);
        }

        void DrawTransfer(float x,float y)
        {
            bool confirmed = world != null;
            var request = pendingDeployment;
            bool joining = request?.intent == "join";
            string code = confirmed ? room : request?.room;
            string stage = confirmed ? "Připravuji první stav zápasu" :
                socket.Running ? "Čekám na přijetí do místnosti" : "Navazuji spojení";
            Fill(new Rect(x+12,y+164,638,316),Plate);
            float align = cameraMotion <= .01f ? 1 : Mathf.SmoothStep(0,1,(Time.unscaledTime-joinedAt)*6);
            Fill(new Rect(x+12+(1-align)*16,y+164,638,5),Amber);
            hudText.Draw(new Rect(x+32,y+189,594,45),stage,heading);
            hudText.Draw(new Rect(x+32,y+256,594,30),"Místnost   /   "+code,section);
            string operation = confirmed ? world.Spec.label+"   /   "+Catalog.Find(catalog.modes,mode)?.label :
                joining ? "Arénu a režim potvrdí hostitelský server." : practiceRequested ? "Výcvik pilota" :
                System.Array.Find(catalog.maps,m=>m.id==request?.arena)?.label+"   /   "+Catalog.Find(catalog.modes,request?.mode)?.label;
            hudText.Draw(new Rect(x+32,y+297,594,30),operation,caption);
            hudText.Draw(new Rect(x+32,y+334,594,30),Catalog.Find(catalog.pilots,request?.character)?.label,caption);
            if (LobbyButton("cancel",new Rect(x+32,y+412,196,44),"Zrušit nasazení",false))
            {
                Disconnect(null);
                effects.InterfaceTone("back");
            }
        }
    }
}
