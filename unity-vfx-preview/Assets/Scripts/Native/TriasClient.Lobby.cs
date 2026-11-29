using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Trias.Native
{
    public sealed partial class TriasClient
    {
        enum LobbyPage { Home, Quick, Create, Join, Pilot, Armory, Settings }

        readonly Dictionary<string, Texture2D> arenaCards = new Dictionary<string, Texture2D>();
        readonly List<string> lobbyControls = new List<string>(36);
        LobbyPage lobbyPage, returnToPage;
        TriasWorld hangar;
        Avatar hangarPilot;
        string hangarKit, lobbyFocus, keyboardButton, lobbyHover;
        bool hangarMale, hangarReady, hordeSupport;
        int previewFaction;
        float hangarStart, pilotSwitchAt, hangarYaw, hoverAt;
        static readonly string[] ModeTitles = { "Týmový boj", "Deathmatch", "Dominance", "Obléhání", "Vlajky", "Horda" };

        void LoadLobby()
        {
            foreach (var map in catalog.maps)
                arenaCards.Add(map.id,Resources.Load<Texture2D>("TRIAS/menu-" + map.id));
            string savedMap = PlayerPrefs.GetString("trias.map",selectedMap);
            if (Array.Exists(catalog.maps,map=>map.id==savedMap)) selectedMap = savedMap;
            selectedMode = SavedChoice("trias.mode",catalog.modes,selectedMode);
            selectedPilot = SavedChoice("trias.pilot",catalog.pilots,selectedPilot);
            fillBots = PlayerPrefs.GetInt("trias.bots",fillBots ? 1 : 0) != 0;
            roomCode = PlayerPrefs.GetString("trias.room","");
            hordeSupport = PlayerPrefs.GetInt("trias.hordeBots",0) != 0;
            if (!Supports(selectedMap,selectedMode)) selectedMode = "tdm";

            static string SavedChoice(string key,Choice[] data,string fallback)
            {
                string saved = PlayerPrefs.GetString(key,fallback);
                return Catalog.Find(data,saved) != null ? saved : fallback;
            }
        }

        static bool Supports(string arena, string game) =>
            game == "horde" ? arena == "relay" : game != "siege" || arena == "basin";

        void SaveLobby(bool saveRoom)
        {
            PlayerPrefs.SetString("trias.map",selectedMap);
            PlayerPrefs.SetString("trias.mode",selectedMode);
            PlayerPrefs.SetString("trias.pilot",selectedPilot);
            PlayerPrefs.SetInt("trias.pilotMale",selectedMale ? 1 : 0);
            PlayerPrefs.SetInt("trias.bots",fillBots ? 1 : 0);
            PlayerPrefs.SetInt("trias.hordeBots",hordeSupport ? 1 : 0);
            PlayerPrefs.SetString("trias.server",serverAddress);
            PlayerPrefs.SetString("trias.nick",nickname);
            if (saveRoom) PlayerPrefs.SetString("trias.room",roomCode);
        }

        static string NewRoomCode() => "TRIAS-" + Guid.NewGuid().ToString("N").Substring(0,6).ToUpperInvariant();
        string QuickRoom() => "QUICK-" + selectedMap.ToUpperInvariant() + "-" + selectedMode.ToUpperInvariant();

        void SubmitLobby()
        {
            if (socket != null) return;
            bool quick = lobbyPage == LobbyPage.Quick || lobbyPage == LobbyPage.Home;
            bool create = lobbyPage == LobbyPage.Create;
            if (create && string.IsNullOrWhiteSpace(roomCode)) roomCode = NewRoomCode();
            SaveLobby(!quick);
            string code = quick ? QuickRoom() : roomCode;
            Join(serverAddress,code,nickname,selectedMap,selectedMode,selectedPilot,quick || fillBots,
                male: selectedMale, intent: create ? "stage" : quick ? null : "join", hordeBots: selectedMode == "horde" && hordeSupport);
            effects.InterfaceTone(socket == null ? "invalid" : "deploy");
        }

        void UpdateLobby(float now)
        {
            if (!hangarReady)
            {
                effects.SetAtmosphere("hangar");
                effects.AmbienceMix(ambienceVolume,false);
                hangarReady = true;
                hangarStart = now;
            }
            LoadOrbitalPlate();
            SetGalleryActive();
            if (LowCostHangar)
            {
                if (hangar != null && hangar.Root.gameObject.activeSelf) hangar.Root.gameObject.SetActive(false);
                return;
            }
            if (hangar == null)
                hangar = new TriasWorld(catalog.maps[0],catalog,"tdm",view,true,orbitalPlate);
            if (!hangar.Root.gameObject.activeSelf) hangar.Root.gameObject.SetActive(true);
            if (InGallery)
            {
                if (hangarPilot != null) hangarPilot.Root.gameObject.SetActive(false);
                UpdateGallery(now);
                hangar.AnimateHangar(now-hangarStart,cameraMotion*visualEffects);
                return;
            }
            if (hangarPilot == null || hangarKit != selectedPilot || hangarFaction != previewFaction || hangarMale != selectedMale)
            {
                if (hangarPilot != null)
                {
                    hangarPilot.Root.gameObject.SetActive(false);
                    Destroy(hangarPilot.Root.gameObject);
                }
                var pilot = Catalog.Find(catalog.pilots,selectedPilot);
                hangarKit = selectedPilot;
                hangarFaction = previewFaction;
                hangar.SetHangarFaction(Catalog.Tint(catalog.teams[previewFaction].color));
                hangarMale = selectedMale;
                pilotSwitchAt = now;
                hangarPilot = MakePreviewPilot(pilot,now);
            }
            float age = now - hangarStart;
            float motion = cameraMotion;
            float settle = 1 - Mathf.SmoothStep(0,1,(now - pilotSwitchAt)*4);
            if (!hangarPilot.Root.gameObject.activeSelf) hangarPilot.Root.gameObject.SetActive(true);
            hangarPilot.Tick(now);
            float angle = selectedPilot switch { "bulwark" => -28, "wraith" => 24, "kestrel" => -34, _ => -14 };
            hangarPilot.Root.rotation = Quaternion.Euler(0,hangarYaw + angle + motion*6*settle,0);
            FrameHangar(now);
            hangar.AnimateHangar(age,motion * visualEffects);
        }

        Avatar MakePreviewPilot(Choice pilot,float now)
        {
            var row = WireValue.Parse($"[\"hangar\",\"{pilot.id}\",2,{previewFaction},0,\"{pilot.id}\",150,0,0,\"{pilot.weapon}\",[],0,0,0,0,-1,-1,0,-1.15,0.07,0,0,0,0,3.141592,0,0,0,0,0,0,null,\"{(selectedMale ? "male" : "female")}\"]");
            var actor = new Avatar(hangar,"hangar",row,hangar.TeamLight[previewFaction]);
            actor.Accept(row,now);
            return actor;
        }

        void CloseHangar()
        {
            hangar?.Dispose();
            if (orbitalPlate != null) Destroy(orbitalPlate);
            orbitalPlate = null;
            pilotGallery = weaponGallery = null;
            galleryPilots = null;

            inspectionRack.Clear();
            framedPage = null;
            hangar = null;
            hangarPilot = null;
            hangarReady = false;
        }

        void DrawLobby(float w,float h)
        {
            if (world == null && LowCostHangar && (orbitalPlate != null || overlay != null))
                GUI.DrawTexture(new Rect(0,0,w,h),orbitalPlate != null ? orbitalPlate : overlay,ScaleMode.ScaleAndCrop);
            float x = (w-1182)*.5f, y = (h-690)*.5f;
            if (Event.current.type == EventType.Layout)
            {
                lobbyControls.Clear();
                keyboardButton = null;
            }
            else if (Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) &&
                     !string.IsNullOrEmpty(lobbyFocus) && !lobbyFocus.StartsWith("field.",StringComparison.Ordinal))
                keyboardButton = lobbyFocus;

            if (stagingState != null) DrawStaging(x,y);
            else if (socket != null) DrawTransfer(x,y);
            else if (lobbyPage == LobbyPage.Home)
                DrawDeparture(x,y,w,h);
            else if (InGallery) DrawGallery(x,y,w,h);
            else
            {
                bool briefing = lobbyPage == LobbyPage.Create || lobbyPage == LobbyPage.Quick;
                float width = briefing || lobbyPage == LobbyPage.Settings || lobbyPage == LobbyPage.Join ? 690 : 452;
                DrawManifest(x,y,width);
                if (lobbyPage == LobbyPage.Settings) DrawLobbySettings(x,y);
                else if (lobbyPage == LobbyPage.Join) DrawJoin(x,y);
                else if (briefing) DrawMatchSetup(x,y);


                if (briefing || lobbyPage == LobbyPage.Join)
                {
                    string action = lobbyPage == LobbyPage.Join ? "Připojit se k místnosti" :
                        lobbyPage == LobbyPage.Create ? "Otevřít lobby a pozvat hráče" : "Nasadit se do rychlé hry";
                    if (LobbyButton("deploy",new Rect(x+16,y+579,658,44),action,true)) SubmitLobby();
                }
                if (!string.IsNullOrEmpty(status) && lobbyPage != LobbyPage.Settings)
                    hudText.Draw(new Rect(x+17,y+538,width-32,40),status,lobbyWrap);
                DrawLobbyFooter(x,y+647);
            }
            HandleLobbyKeys();
        }

        void DrawMatchSetup(float x,float y)
        {
            var arena = Array.Find(catalog.maps,map=>map.id==selectedMap);
            if (arenaCards.TryGetValue(selectedMap,out var picture) && picture != null)
                GUI.DrawTexture(new Rect(x+16,y+110,658,146),picture,ScaleMode.ScaleAndCrop);
            Fill(new Rect(x+16,y+214,658,42),Plate);
            hudText.Draw(new Rect(x+28,y+216,624,37),arena.label,heading);
            for (int i=0; i<catalog.maps.Length; i++)
            {
                var map = catalog.maps[i];
                if (!LobbyButton("map."+map.id,new Rect(x+16+i*165,y+265,158,40),map.label,map.id==selectedMap)) continue;
                effects.InterfaceTone("select");
                selectedMap = map.id;
                if (!Supports(selectedMap,selectedMode)) selectedMode = "tdm";
                SaveLobby(false);
            }
            hudText.Draw(new Rect(x+16,y+310,658,36),arena.description,lobbyWrap);
            for (int i=0;i<catalog.modes.Length;i++)
            {
                var game = catalog.modes[i];
                Rect box = new Rect(x+16+i*110,y+375,104,55);
                bool selected = selectedMode==game.id;
                if (LobbyButton("mode."+game.id,box,null,selected))
                {
                    selectedMode = game.id;
                    if (game.id == "siege") selectedMap = "basin";
                    if (game.id == "horde") selectedMap = "relay";
                    SaveLobby(false);
                    effects.InterfaceTone("select");
                }
                DrawModeMark(new Vector2(box.x+15,box.y+16),i,selected?PorcelainInk:Chalk);
                hudText.Draw(new Rect(box.x+27,box.y+4,75,24),game.@short,selected ? manifestInk : section);
                hudText.Draw(new Rect(box.x+7,box.y+29,97,23),ModeTitles[i],selected ? manifestSmallInk : caption);
            }
            hudText.Draw(new Rect(x+16,y+348,658,22),"Obléhání na Meridian Basin   /   Horda na Relay Station",caption);
            var modeChoice = Catalog.Find(catalog.modes,selectedMode);
            hudText.Draw(new Rect(x+16,y+437,658,37),modeChoice.description,lobbyWrap);
            bool horde = selectedMode == "horde";
            hudText.Draw(new Rect(x+16,y+475,318,22),horde ? "1–4 obránci · 8 vln" : selectedMode=="ffa" ? "Až 12 hráčů · každý za sebe" : "Až 12 hráčů · tři týmy po čtyřech",caption);
            if (horde)
            {
                Fill(new Rect(x+704,y+444,478,166),Plate);
                hudText.Draw(new Rect(x+723,y+457,438,39),"Obrana jádra",heading);
                hudText.Draw(new Rect(x+723,y+510,438,84),"Mezi vlnami rozdělte společný šrot na opravy, barikády a věže. V radě hlasujte o podpoře pro další vlnu.",lobbyWrap);
            }
            if (lobbyPage == LobbyPage.Quick)
                hudText.Draw(new Rect(x+16,y+505,315,23),"Místnost " + QuickRoom(),caption);
            else
            {
                hudText.Draw(new Rect(x+16,y+506,100,23),"Kód místnosti",caption);
                roomCode = LobbyField("field.create",new Rect(x+122,y+498,204,32),roomCode,24);
            }
            if (horde && LobbyButton("horde-bots",new Rect(x+349,y+498,201,32),hordeSupport ? "Boti brání jádro" : "Obrana bez botů",hordeSupport))
            {
                effects.InterfaceTone("select");
                hordeSupport = !hordeSupport;
                SaveLobby(false);
            }
            if (!horde && lobbyPage == LobbyPage.Create &&
                LobbyButton("bots",new Rect(x+349,y+498,201,32),fillBots ? "Boti zapnuti" : "Boti vypnuti",fillBots))
            {
                effects.InterfaceTone("select");
                fillBots = !fillBots;
                SaveLobby(false);
            }
        }

        void DrawJoin(float x,float y)
        {
            hudText.Draw(new Rect(x+17,y+193,650,40),"Připojit se k posádce",heading);
            hudText.Draw(new Rect(x+17,y+246,620,50),"Použij kód od hostitele. Arénu, režim a nastavení místnosti načteš ze serveru.",lobbyWrap);
            hudText.Draw(new Rect(x+17,y+323,148,30),"Kód místnosti",section);
            roomCode = LobbyField("field.join",new Rect(x+17,y+357,389,45),roomCode,24);
            if (LobbyButton("join.invite",new Rect(x+422,y+357,247,45),"Z pozvánky",false))
            {
                ReceiveInvite(GUIUtility.systemCopyBuffer);
                effects.InterfaceTone(socket != null ? "deploy" : "invalid");
            }
            hudText.Draw(new Rect(x+18,y+425,637,28),"Server   /   "+serverAddress,section);
            if (LobbyButton("join.server",new Rect(x+17,y+465,275,39),"Upravit připojení",false)) OpenStation(LobbyPage.Settings);
        }

        GUIStyle lobbyWrap;
        void DrawLobbyFooter(float x,float y)
        {
            GUI.enabled = socket == null;
            if (LobbyButton("practice",new Rect(x,y,214,41),"Výcvik pilota",false)) StartPractice();
            if (LobbyButton("training",new Rect(x+224,y,190,41),"Trénink offline",false))
            {
                SaveLobby(false);
                SceneManager.LoadScene("Relay Station");
            }
            if (LobbyButton("settings",new Rect(x+424,y,150,41),"Nastavení",lobbyPage == LobbyPage.Settings))
            {
                if (lobbyPage != LobbyPage.Settings) OpenStation(LobbyPage.Settings);
            }
            if (LobbyButton("exit",new Rect(x+584,y,106,41),"Ukončit",false))
            {
                SaveLobby(false);
                Application.Quit();
            }
            GUI.enabled = true;
        }

        void DrawLobbySettings(float x,float y)
        {

            hudText.Draw(new Rect(x+21,y+123,630,37),"Obraz, ovládání a zvuk",heading);
            DrawFeelOptions(new Rect(x+22,y+177,440,34));
            DisplayOptions(new Rect(x+480,y+201,190,34),true);
            if (LobbyButton("radio.test",new Rect(x+480,y+413,179,30),"Vyzkoušet rádio",false))
                PreviewBotRadio();
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (LobbyButton("invite.install",new Rect(x+278,y+577,383,42),"Povolit klikací pozvánky",false))
                RegisterWindowsInvites();
#endif
            hudText.Draw(new Rect(x+22,y+624,635,19),status,caption);
            hudText.Draw(new Rect(x+21,y+480,630,34),"Pokročilé připojení",heading);
            hudText.Draw(new Rect(x+22,y+508,420,22),"Adresa herního serveru",caption);
            hudText.Draw(new Rect(x+460,y+508,190,22),"Přezdívka",caption);
            serverAddress = LobbyField("field.server",new Rect(x+22,y+531,422,34),serverAddress,160);
            nickname = LobbyField("field.player",new Rect(x+460,y+531,207,34),nickname,18);
            if (LobbyButton("back",new Rect(x+22,y+577,206,42),"Hotovo",true)) CloseLobbySettings();
        }

        void CloseLobbySettings()
        {
            SetStation(returnToPage);
            SaveLobby(false);
            effects.InterfaceTone("back");
        }

        bool LobbyButton(string id,Rect box,string label,bool selected, bool customFace = false)
        {
            if (GUI.enabled && Event.current.type == EventType.Layout) lobbyControls.Add(id);
            if (!customFace && lobbyFocus == id)
            {
                Fill(new Rect(box.x-2,box.y-2,box.width+4,box.height+4),Chalk);
            }
            bool clicked = customFace ? GUI.Button(box,GUIContent.none,GUIStyle.none) : ManifestButton(box,label,selected);
            bool hover = GUI.enabled && box.Contains(Event.current.mousePosition);
            if (hover && lobbyHover != id)
            {
                lobbyHover = id;
                hoverAt = Time.unscaledTime;
            }
            if (hover && !customFace)
            {
                float amount = cameraMotion > .01f ? Mathf.Clamp01((Time.unscaledTime-hoverAt)*12) : 1;
                Fill(new Rect(box.x+2,box.yMax-2,(box.width-4)*amount,1),selected ? Amber : Chalk);
            }
            if (!GUI.enabled || (!clicked && keyboardButton != id)) return false;
            lobbyFocus = id;
            GUI.FocusControl(null);
            if (Event.current.type == EventType.KeyDown) Event.current.Use();
            keyboardButton = null;
            return true;
        }

        string LobbyField(string id,Rect box,string value,int max)
        {
            if (GUI.enabled && Event.current.type == EventType.Layout) lobbyControls.Add(id);
            if (Event.current.type == EventType.MouseDown && box.Contains(Event.current.mousePosition)) lobbyFocus = id;
            GUI.SetNextControlName(id);
            if (GUI.GetNameOfFocusedControl()==id || lobbyFocus==id)
                Fill(new Rect(box.x-2,box.y-2,box.width+4,box.height+4),Chalk);
            return GUI.TextField(box,value,max,field);
        }

        void HandleLobbyKeys()
        {
            var evt = Event.current;
            if (evt.type != EventType.KeyDown) return;
            if (evt.keyCode == KeyCode.Escape && socket == null && lobbyPage == LobbyPage.Settings)
            {
                CloseLobbySettings();
                evt.Use();
            }
            else if (evt.keyCode == KeyCode.Escape && socket != null)
            {
                Disconnect(null);
                evt.Use();
            }
            else if (evt.keyCode == KeyCode.Escape && lobbyPage != LobbyPage.Home)
            {
                OpenStation(LobbyPage.Home);
                evt.Use();
            }
            else if (evt.keyCode == KeyCode.Tab && lobbyControls.Count > 0)
            {
                string active = GUI.GetNameOfFocusedControl();
                int index = lobbyControls.IndexOf(string.IsNullOrEmpty(active) ? lobbyFocus : active);
                index = index < 0 ? (evt.shift ? lobbyControls.Count-1 : 0) :
                    (index + (evt.shift ? -1 : 1) + lobbyControls.Count)%lobbyControls.Count;
                lobbyFocus = lobbyControls[index];
                GUI.FocusControl(lobbyFocus.StartsWith("field.",StringComparison.Ordinal) ? lobbyFocus : null);
                effects.InterfaceTone("navigate");
                evt.Use();
            }
        }

        static void DrawModeMark(Vector2 at,int mode,Color tint)
        {
            void Line(float x,float y,float endX,float endY) =>
                Stroke(at+new Vector2(x,y),at+new Vector2(endX,endY),1.6f,tint);
            switch (mode)
            {
                case 0:
                    Line(-6,4,-3,-5);
                    Line(-1,4,2,-5);
                    Line(4,4,7,-5);
                    break;
                case 1:
                    Line(-7,0,-2,0);
                    Line(2,0,7,0);
                    Line(0,-7,0,-2);
                    Line(0,2,0,7);
                    break;
                case 2:
                case 3:
                case 5:
                    Arc(at,6,0,360,tint,1.8f,mode == 2 ? 3 : mode == 3 ? 4 : 6);
                    if (mode == 5) Fill(new Rect(at.x-1,at.y-1,2,2),tint);
                    break;
                default:
                    Line(-4,6,-4,-6);
                    Line(-4,-6,5,-3);
                    Line(5,-3,-4,1);
                    break;
            }
        }
    }
}
