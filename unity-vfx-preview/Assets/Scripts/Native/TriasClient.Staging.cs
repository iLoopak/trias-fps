using System;
using UnityEngine;

namespace Trias.Native
{
    public sealed partial class TriasClient
    {
        WireValue stagingState;
        bool stagingStarting;

        void StartStagedMatch()
        {
            if (stagingState == null || !stagingState["host"].Bool || stagingStarting) return;
            stagingStarting = socket.Send("{\"type\":\"stage-start\"}");
            if (stagingStarting) { joinedAt = Time.unscaledTime; effects.InterfaceTone("deploy"); }
        }

        void DrawStaging(float x,float y)
        {
            BoardingStyles();
            var state = stagingState;
            bool host = state["host"].Bool;
            var players = state["players"];
            int capacity = state["capacity"].Int;
            string arena = Array.Find(catalog.maps,m=>m.id==state["arena"].Text)?.label;
            string game = Catalog.Find(catalog.modes,state["mode"].Text)?.label;
            Fill(new Rect(x,y+22,590,599),Plate);
            KeyFace(new Rect(x+10,y+10,580,86),Paper);
            hudText.Draw(new Rect(x+29,y+17,542,72),"Předletová sestava",ticketArena);
            hudText.Draw(new Rect(x+21,y+109,548,34),arena+"   /   "+game,section);
            hudText.Draw(new Rect(x+21,y+148,548,31),"Kód místnosti   /   "+room,section);
            bool local = sessionEndpoint.IsLoopback && string.IsNullOrEmpty(state["lan"].Text);
            if (LobbyButton("stage.copy",new Rect(x+20,y+190,263,46),
                Time.unscaledTime<inviteCopiedUntil?"Pozvánka zkopírována":"Kopírovat pozvánku",true))
            {
                CopyInvite(false);
                effects.InterfaceTone("select");
            }
            if (LobbyButton("stage.code",new Rect(x+293,y+190,274,46),"Kopírovat kód",false))
            {
                GUIUtility.systemCopyBuffer = room;
                effects.InterfaceTone("select");
                status = "Kód místnosti zkopírován.";
            }
            hudText.Draw(new Rect(x+22,y+245,542,45),local ?
                "Tato pozvánka funguje jen na tomto počítači. Pro hru s přáteli použij síťový server." :
                "Pošli odkaz přátelům. Kód lze zadat na stejném serveru ve volbě Připojit se.",lobbyWrap);
            hudText.Draw(new Rect(x+21,y+295,545,27),$"Piloti na palubě   {players.Count} / {capacity}",section);
            for (int i=0;i<players.Count;i++)
            {
                var member = players[i];
                var cell = new Rect(x+21+(i/6)*278,y+332+(i%6)*25,270,24);
                if (member["host"].Bool) Fill(new Rect(cell.x,cell.y+6,3,12),SignalOrange);
                hudText.Draw(new Rect(cell.x+9,cell.y,cell.width-10,24),member["name"].Text+
                    (member["host"].Bool?"   ·   hostitel":""),caption);
            }
            hudText.Draw(new Rect(x+22,y+495,545,35),status ?? (host ?
                "Zápas začne, až vyšleš sestavu do arény." : "Čekáme, až hostitel spustí zápas."),lobbyWrap);
            if (host && !stagingStarting && LobbyButton("stage.start",new Rect(x+20,y+550,310,49),"Nasadit celou sestavu",true))
            {
                StartStagedMatch();
            }
            if (stagingStarting) hudText.Draw(new Rect(x+22,y+550,305,45),"Nasazení zahájeno…",section);
            if (LobbyButton("stage.leave",new Rect(x+344,y+550,223,49),"Opustit lobby",false))
            {
                Disconnect(null);
                effects.InterfaceTone("back");
            }
        }
    }
}
