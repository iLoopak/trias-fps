using UnityEngine;

namespace Trias.Native
{
    internal sealed partial class TriasWorld
    {
        Transform hangarCourier, hangarBeacon;
        Material hangarLamp;
        Light pilotBounce;
        Color hangarSignal = new Color(.66f,.87f,.88f);

        internal void SetHangarFaction(Color accent)
        {
            hangarSignal = Color.Lerp(Color.white,accent,.55f);
            pilotBounce.color = Color.Lerp(new Color(.93f,.82f,.71f),accent,.22f);
        }

        Transform gateRotor;

        void BuildHangar(Texture2D orbitalPlate)
        {
            if (orbitalSky != null)
            {
                orbitalSky.SetFloat("_SkyScene", 2);
                orbitalSky.SetVector("_Planet", new Vector4(-.44f, .34f, -1, .40f));
                orbitalSky.SetColor("_Body", Catalog.Tint("#62799b"));
                orbitalSky.SetColor("_LightColor", Catalog.Tint("#b4c7df"));
            }
            RenderSettings.ambientSkyColor = Catalog.Tint("#93aabd");
            RenderSettings.ambientEquatorColor = Catalog.Tint("#657582");
            var graphite = MaterialAt("#293a49", false, "bulkhead");
            var deck = MaterialAt("#657786", false, "deck");
            deck.mainTextureScale = new Vector2(6,4);
            var brass = SafetyAmber;
            var amber = MaterialAt("#e8a065", true);
            hangarLamp = MaterialAt("#a9dde0", true);
            Armor(Root, deck, new Vector3(0,-.17f,-.2f), new Vector3(11,.34f,8));
            var rails = Group(Root,"Panoramic observation window",new Vector3(0,0,-3.5f));
            for (int side = -1; side <= 1; side += 2)
            {
                var rib = Armor(rails,graphite,new Vector3(side*3.1f,2.1f,0),new Vector3(.43f,4.4f,.55f));
                rib.localRotation = Quaternion.Euler(0,0,side*13);
                Armor(rails,Porcelain,new Vector3(side*3.23f,2.5f,.34f),new Vector3(.33f,2.1f,.17f))
                    .localRotation = rib.localRotation;
                Armor(rails,brass,new Vector3(side*3.15f,.12f,.09f),new Vector3(3.2f,.11f,.17f));
            }
            if (orbitalPlate != null)
            {
                var vista = GameObject.CreatePrimitive(PrimitiveType.Quad);
                vista.name = "Distant orbital shipyard";
                vista.transform.SetParent(Root,false);
                vista.transform.localPosition = new Vector3(0,9,-83);
                vista.transform.localRotation = Quaternion.Euler(0,180,0);
                vista.transform.localScale = new Vector3(174,174*orbitalPlate.height/orbitalPlate.width,1);
                vista.GetComponent<Collider>().enabled = false;
                var surface = vista.GetComponent<MeshRenderer>();
                var shader = Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
                var matte = new Material(shader) { mainTexture = orbitalPlate };
                Paint.Add(matte);
                surface.sharedMaterial = matte;
                surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                surface.receiveShadows = false;
            }
            // Three separated ceramic jaws expose the orbital horizon through their centre.
            var bearing = Group(Root,"Launch aperture",new Vector3(-4,2.3f,-11));
            bearing.localRotation = Quaternion.Euler(72,-26,23);
            gateRotor = Group(bearing,"Phase gate race");
            for (int i=0;i<3;i++)
            {
                var jaw = Group(gateRotor,"Ceramic jaw");
                jaw.localRotation = Quaternion.Euler(0,i*120,0);
                CeramicArc(jaw,graphite,Vector3.zero,new Vector3(4.6f,.52f,4.6f),103);
                CeramicArc(jaw,Porcelain,Vector3.up*.32f,new Vector3(4.53f,.26f,4.53f),83);
                CeramicArc(jaw,amber,Vector3.up*.19f,new Vector3(3.67f,.075f,3.67f),67);
            }
            pilotBounce = Group(Root,"Pilot bounce",new Vector3(-1.3f,2.4f,1.4f)).gameObject.AddComponent<Light>();
            pilotBounce.type = LightType.Point;
            pilotBounce.color = Catalog.Tint("#edc097");
            pilotBounce.intensity = 2.4f;
            pilotBounce.range = 4;
            pilotBounce.shadows = LightShadows.None;
            var stand = Group(Root,"Deployment stand",new Vector3(-1.15f,.02f,0));
            Part(stand,graphite,Vector3.zero,new Vector3(1.38f,.04f,1.38f),PrimitiveType.Cylinder);
            for (int i=0;i<3;i++)
            {
                var stage = Group(stand, "Ceramic launch cradle");
                stage.localRotation = Quaternion.Euler(0,i*120,0);
                CeramicArc(stage,Porcelain,new Vector3(0,.043f,0),new Vector3(.75f,.15f,.75f),91);
                CeramicArc(stage,amber,new Vector3(0,.12f,0),new Vector3(.63f,.021f,.63f),44);
            }
            hangarBeacon = Armor(stand,hangarLamp,new Vector3(.56f,.063f,.52f),new Vector3(.16f,.031f,.078f),false);
            var gantry = Group(Root,"Cargo gantry",new Vector3(-18,1,-39));
            gantry.localRotation = Quaternion.Euler(0,-25,-14);
            Kit.SpaceFixture(gantry,"monorail_trackStraight",new Vector3(37,2.2f,4.7f),new Vector3(0,1.7f,0),90,
                (graphite,Dark,Glass,brass));
            Armor(gantry,amber,new Vector3(0,3.9f,-1),new Vector3(28,.18f,.18f),false);
            hangarCourier = Group(Root,"Distant transfer shuttle",new Vector3(8,9,-44));
            Kit.Spacecraft(hangarCourier,"craft_cargoB",13,Steel,graphite,Glass,brass);
        }

        internal void AnimateHangar(float age, float motion)
        {
            if (gateRotor != null) gateRotor.localRotation = Quaternion.Euler(0,17+age*2.2f*motion,0);
            if (hangarCourier != null)
            {
                hangarCourier.localPosition = new Vector3(8 + Mathf.Sin(age*.23f)*17*motion,9 + Mathf.Sin(age*.39f)*1.2f*motion,-44);
                hangarCourier.localRotation = Quaternion.Euler(4,77 + Mathf.Sin(age*.24f)*12*motion,-9);
            }
            if (hangarBeacon != null)
                hangarLamp.color = Color.Lerp(hangarSignal,hangarSignal*.68f,
                    (.5f + .5f*Mathf.Sin(age*2.7f))*motion*.58f);
        }
    }
}
