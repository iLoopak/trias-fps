using UnityEngine;

namespace Trias.Native
{
    public sealed partial class TriasClient
    {
        Transform pilotGallery, weaponGallery;
        Avatar[] galleryPilots;
        Transform[] pilotLamps;
        int suitFaction=-1;
        bool suitMale;
        bool InGallery => lobbyPage==LobbyPage.Pilot || lobbyPage==LobbyPage.Armory;
        static readonly Vector3 Muster = new Vector3(18,0,0);
        static readonly Vector3 Bench = new Vector3(-18,0,0);
        static Vector3 Berth(int i) => new Vector3((1.5f-i)*1.65f,.13f,.32f*(i-1.5f));
        // The centre cradle is the service lift; the four storage clamps stay in pairs.
        static Vector3 ClampPosition(int slot) => slot switch {
            0 => new Vector3(0,1.16f,.50f), 1 => new Vector3(1.62f,1.66f,-.30f),
            2 => new Vector3(1.62f,.86f,-.30f), 3 => new Vector3(-1.62f,1.66f,-.30f),
            _ => new Vector3(-1.62f,.86f,-.30f) };
        int WeaponSlot(int i) => i==inspectionIndex ? 0 : i<inspectionIndex ? i+1 : i;

        void SetGalleryActive()
        {
            if (pilotGallery!=null && pilotGallery.gameObject.activeSelf!=(lobbyPage==LobbyPage.Pilot))
                pilotGallery.gameObject.SetActive(lobbyPage==LobbyPage.Pilot);
            if (weaponGallery!=null && weaponGallery.gameObject.activeSelf!=(lobbyPage==LobbyPage.Armory))
                weaponGallery.gameObject.SetActive(lobbyPage==LobbyPage.Armory);
        }

        void DeckPlate(Transform parent,Material material,Vector3 at,Vector3 size)
            => hangar.Armor(parent,material,at,size,false);

        void BuildMuster()
        {
            pilotGallery=TriasWorld.Group(hangar.Root,"Pilot berths",Muster);
            DeckPlate(pilotGallery,hangar.Graphite,new Vector3(0,-.18f,.6f),new Vector3(11,.34f,6));
            pilotLamps=new Transform[catalog.pilots.Length];
            for(int i=0;i<pilotLamps.Length;i++)
            {
                var berth=TriasWorld.Group(pilotGallery,"Suit cradle",Berth(i)-Vector3.up*.13f);
                TriasWorld.Part(berth,hangar.Dark,Vector3.up*.05f,new Vector3(1.46f,.055f,1.46f),PrimitiveType.Cylinder);
                for(int jaw=0;jaw<3;jaw++)
                {
                    var segment=TriasWorld.Group(berth,"Cradle shoe");
                    segment.localRotation=Quaternion.Euler(0,jaw*120,0);
                    hangar.CeramicArc(segment,hangar.Porcelain,Vector3.up*.11f,new Vector3(.72f,.09f,.72f),81);
                }
                pilotLamps[i]=hangar.CeramicArc(berth,hangar.TeamNeutral,new Vector3(0,.16f,0),new Vector3(.62f,.035f,.62f),142);
                DeckPlate(berth,hangar.Hardware,new Vector3(.47f,.94f,-.52f),new Vector3(.09f,1.85f,.13f));
                DeckPlate(berth,hangar.Insulation,new Vector3(.30f,1.83f,-.52f),new Vector3(.42f,.15f,.22f));
            }
        }

        void BuildBench()
        {
            weaponGallery=TriasWorld.Group(hangar.Root,"Armory service bench",Bench);
            DeckPlate(weaponGallery,hangar.Graphite,new Vector3(0,1,-.92f),new Vector3(6.7f,3.8f,.3f));
            for(int side=-1;side<=1;side+=2)
            {
                DeckPlate(weaponGallery,hangar.Hardware,new Vector3(side*2.48f,1.16f,-.66f),new Vector3(.09f,2.45f,.20f));
                DeckPlate(weaponGallery,hangar.Insulation,new Vector3(side*2.49f,2.11f,-.53f),new Vector3(.15f,.60f,.12f));
                DeckPlate(weaponGallery,hangar.TeamNeutral,new Vector3(side*1.60f,2.13f,-.66f),new Vector3(1.35f,.018f,.025f));
            }
            for(int i=0;i<5;i++)
            {
                Vector3 at=ClampPosition(i);
                if(i==0)
                {
                    TriasWorld.Part(weaponGallery,hangar.Dark,new Vector3(0,.35f,.48f),new Vector3(1.6f,.28f,1.35f),PrimitiveType.Cylinder);
                    for(int j=0;j<3;j++)
                    {
                        var jaw=TriasWorld.Group(weaponGallery,"Service lift jaw",new Vector3(0,.64f,.48f));
                        jaw.localRotation=Quaternion.Euler(0,120*j,0);
                        hangar.CeramicArc(jaw,hangar.Porcelain,Vector3.zero,new Vector3(.82f,.16f,.72f),94);
                    }
                }
                else
                {
                    DeckPlate(weaponGallery,hangar.Dark,at+new Vector3(0,0,-.43f),new Vector3(1.52f,.71f,.08f));
                    DeckPlate(weaponGallery,hangar.Steel,at+new Vector3(0,-.19f,-.13f),new Vector3(1.2f,.045f,.31f));
                    for(int j=-1;j<=1;j+=2)
                        DeckPlate(weaponGallery,hangar.Insulation,at+new Vector3(j*.33f,-.105f,-.05f),new Vector3(.052f,.19f,.13f));
                }
            }
            foreach(var gun in catalog.weapons)
            {
                var root=TriasWorld.Group(weaponGallery,gun.label);
                var accent=hangar.MaterialAt(gun.color,true);
                PhaseArmory.Build(hangar,root,gun.id,accent);
                inspectionRack.Add(gun.id,(root,new WeaponHandling(hangar,root,gun.id,accent,false)));
            }
        }

        void UpdateGallery(float now)
        {
            bool pilots=lobbyPage==LobbyPage.Pilot;
            int chosen=System.Array.FindIndex(catalog.pilots,p=>p.id==selectedPilot);
            if(pilots)
            {
                if(pilotGallery==null) BuildMuster();
                if(galleryPilots==null || suitFaction!=previewFaction || suitMale!=selectedMale)
                {
                    if(galleryPilots!=null) foreach(var old in galleryPilots)
                    { old.Root.gameObject.SetActive(false); Destroy(old.Root.gameObject); }
                    galleryPilots=new Avatar[catalog.pilots.Length];
                    suitMale=selectedMale;
                    suitFaction=previewFaction;
                    for(int i=0;i<galleryPilots.Length;i++)
                    {
                        var actor=MakePreviewPilot(catalog.pilots[i],now);
                        actor.Root.SetParent(pilotGallery,true);
                        galleryPilots[i]=actor;
                    }
                }
                for(int i=0;i<galleryPilots.Length;i++)
                {
                    var actor=galleryPilots[i];
                    actor.Tick(now);
                    actor.Root.SetPositionAndRotation(Muster+Berth(i),Quaternion.Euler(0,-20+i*8+(i==chosen?hangarYaw:0),0));
                    pilotLamps[i].gameObject.SetActive(i==chosen);
                }
            }
            else
            {
                if(weaponGallery==null) BuildBench();
                for(int i=0;i<catalog.weapons.Length;i++)
                {
                    var gun=catalog.weapons[i];
                    var exhibit=inspectionRack[gun.id];
                    bool raised=i==inspectionIndex;
                    exhibit.Root.localPosition=ClampPosition(WeaponSlot(i));
                    exhibit.Root.localRotation=Quaternion.Euler(raised?8:0,raised?76+inspectionYaw:90,raised?-7:0);
                    exhibit.Root.localScale=Vector3.one*(raised?1.42f:1.15f);
                    float service=(now-serviceStarted)/gun.reload;
                    exhibit.Handling.Update(raised && service<1?WeaponHandling.At(gun.id,service):default,0,motion:cameraMotion);
                }
            }
            // Keep all bays in view on narrower displays, without stretching the scene.
            float fit=Mathf.Max(1,1.78f/view.aspect);
            Vector3 eye=pilots ? Muster+new Vector3(0,1.42f,5.55f*fit) : Bench+new Vector3(0,1.65f,4.35f*fit);
            float pitch=pilots?4:6;
            if(pilots && helmet) eye=Muster+Berth(chosen)+new Vector3(0,1.54f,1.22f);
            view.transform.SetPositionAndRotation(eye,Quaternion.Euler(pitch,180,0));
            view.fieldOfView=pilots?(helmet?33:43):39;
            framedPage=null;
        }

        Vector2 GalleryPoint(Vector3 world,float w,float h)
        {
            Vector3 p=view.WorldToViewportPoint(world);
            return new Vector2(p.x*w,(1-p.y)*h);
        }

        void SelectGalleryItem(int i)
        {
            if(lobbyPage==LobbyPage.Pilot)
            {
                selectedPilot=catalog.pilots[i].id;
                hangarYaw=0;
                SaveLobby(false);
            }
            else
            {
                inspectionIndex=i;
                inspectionYaw=0;
                serviceStarted=float.NegativeInfinity;
            }
            effects.InterfaceTone("select");
        }

        void DrawGallery(float x,float y,float w,float h)
        {
            BoardingStyles();
            PrepareSelectors();
            bool pilots=lobbyPage==LobbyPage.Pilot;
            var items=pilots?catalog.pilots:catalog.weapons;
            if ((pilots?pilotGallery:weaponGallery)==null) return;
            int chosen=pilots?System.Array.FindIndex(items,p=>p.id==selectedPilot):inspectionIndex;
            var item=items[chosen];
            // Only small labels follow world-space anchors. The objects themselves are selectable.
            for(int i=0;i<items.Length;i++)
            {
                bool selected=i==chosen;
                if(pilots && helmet) break;
                Vector3 at=pilots?Muster+Berth(i):Bench+ClampPosition(WeaponSlot(i));
                Vector2 foot=GalleryPoint(at+(pilots?new Vector3(0,.02f,.52f):Vector3.down*(selected?.35f:.24f)),w,h);
                Vector2 head=GalleryPoint(at+Vector3.up*(pilots?1.85f:.26f),w,h);
                float width=pilots?128:selected?180:145;
                float reach=pilots?.48f:selected?.68f:.58f;
                float projectedWidth=Mathf.Abs(GalleryPoint(at+Vector3.right*reach,w,h).x-head.x)*2;
                width=Mathf.Max(width,projectedWidth);
                var hit=new Rect(foot.x-width*.5f,head.y,width,Mathf.Max(30,foot.y-head.y+26));
                string id=(pilots?"berth.":"clamp.")+items[i].id;
                bool hover=hit.Contains(Event.current.mousePosition)||lobbyFocus==id;
                var tag=new Rect(foot.x-53,foot.y,106,24);
                Fill(tag,selected?SignalOrange:hover?Paper:Plate);
                hudText.Draw(new Rect(tag.x+8,tag.y,94,24),items[i].label,selected||hover?ticketMeta:caption);
                if(LobbyButton(id,hit,null,false,true) && !selected)
                {
                    SelectGalleryItem(i);
                }
            }
            GUI.DrawTexture(new Rect(0,h-160,w,160),homeShade);
            if (LobbyButton("gallery.back",new Rect(x,y+10,155,38),"←   Na palubu",false)) OpenStation(LobbyPage.Home);
            hudText.Draw(new Rect(x,y+53,550,50),pilots?"Hangár":"Zbrojnice",heading);
            hudText.Draw(new Rect(x,y+570,380,53),item.label,instrumentTitle);
            string primary=pilots?item.description:item.shot.projectile!=null && item.shot.projectile.speed>0?"Projektil s plošným zásahem":item.shot.pattern is {Length:>1}?"Rozptyl na krátkou vzdálenost":item.id=="lance"?"Přesná střela na dlouhou vzdálenost":"Rychlá souvislá palba";
            hudText.Draw(new Rect(x,y+627,545,50),pilots?primary:primary+"   /   "+item.alt.label,section);
            if(pilots)
            {
                if(LobbyButton("gallery.frame",new Rect(x+572,y+631,140,37),selectedMale?"Mužská verze":"Ženská verze",false))
                {selectedMale=!selectedMale; SaveLobby(false);effects.InterfaceTone("select");}
                if(LobbyButton("gallery.faction",new Rect(x+720,y+631,147,37),"Náhled "+catalog.teams[previewFaction].name,false))
                {previewFaction=(previewFaction+1)%catalog.teams.Length; effects.InterfaceTone("faction",previewFaction);}
                if(LobbyButton("gallery.detail",new Rect(x+875,y+631,167,37),helmet?"Celá sestava":"Detail přilby",false)) helmet=!helmet;
            }
            else if(LobbyButton("gallery.reload",new Rect(x+822,y+631,220,37),"Předvést přebití",false))
            {serviceStarted=Time.unscaledTime;effects.InterfaceTone("select");}
            if(LobbyButton("gallery.left",new Rect(x+1050,y+631,58,37),"←",false)) Turn(-20);
            if(LobbyButton("gallery.right",new Rect(x+1118,y+631,58,37),"→",false)) Turn(20);
            var evt=Event.current;
            if(evt.type==EventType.MouseDrag && evt.button==1) {Turn(-evt.delta.x*.55f);evt.Use();}
            void Turn(float degrees) { if(pilots) hangarYaw+=degrees; else inspectionYaw+=degrees; }
        }


    }
}
