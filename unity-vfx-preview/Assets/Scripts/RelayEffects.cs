using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Trias.Preview
{
    public sealed class RelayEffects : MonoBehaviour
    {
        public ParticleSystem muzzle, impact, rift, arrival;
        public Material tracerMaterial, orbMaterial, haloMaterial;
        public Mesh haloMesh;
        public Light flash;
        public Transform listener;

        static readonly Color Rift = new Color(1f, 0.27f, 0.79f);
        static readonly Color Matter = new Color(1, 0.84f, 0.60f);
        readonly LineRenderer[] traces = new LineRenderer[24];
        readonly float[] traceTimes = new float[24];
        readonly float[] traceWidths = new float[24];
        readonly float[] traceLifetimes = new float[24];
        readonly Transform[] halos = new Transform[16];
        readonly float[] haloTimes = new float[16];
        readonly float[] haloDuration = new float[16];
        readonly float[] haloExtent = new float[16];
        readonly bool[] haloConverges = new bool[16];
        // Metres per second of eased displacement over a halo's life (zero for the classic in-place rings).
        readonly Vector3[] haloDrift = new Vector3[16];
        readonly Vector3[] haloOrigin = new Vector3[16];
        Mesh ceramicFragments;
        readonly MeshFilter[] haloFilters = new MeshFilter[16];
        readonly Mesh[] factionGlyphs = new Mesh[3];
        readonly Renderer[] haloRenderers = new Renderer[16];
        MaterialPropertyBlock haloColor;
        int lineIndex, ringIndex;
        int impactFrame, impactRemaining;
        float pulseLevel, flashAt;
        AudioSource speaker;
        AudioSource boots;
        AudioSource telemetry, combatEvent, accent;
        float telemetryUntil, eventUntil, duckUntil;
        int telemetryRank;
        AudioClip critical;
        readonly AudioSource[] firingVoices = new AudioSource[4];
        int firingVoice;
        AudioSource atmosphere, radioVoice, menuMusic;
        AudioClip weaponPickup, powerPickup;
        float musicGain;
        bool menuMusicWanted;
        float ambienceGain, rhythmLevel, rhythmTarget;
        AudioClip pulseCue, riftCue, arrivalCue, reloadCue, foot, hurtCue, confirm, shield, kill, waveCue, clearCue, menuClick, landing;
        AudioClip focusedCue, riftShot, shieldBreak, dryClick, equipCue, soil, water, thruster, dodge, airJump, pad, grenadeBlast;
        AudioClip infectedGrowl, infectedSpit, infectedStrike;
        AudioClip phaseForm, phaseFire, phaseFade, phaseRupture, nearMissCue, shieldReturnCue;
        AudioClip menuBack, menuInvalid, menuDeploy, menuResult;
        readonly AudioClip[] factionEntry = new AudioClip[3];
        readonly AudioSource[] voices = new AudioSource[20];
        readonly AudioLowPassFilter[] filters = new AudioLowPassFilter[20];
        readonly float[] voicePriority = new float[20];
        readonly float[] voiceGain = new float[20];
        readonly bool[] voiceIsReport = new bool[20];
        float reportGain = 1;
        readonly System.Collections.Generic.Dictionary<string, AudioClip> beds = new System.Collections.Generic.Dictionary<string, AudioClip>();
        int stepCount;
        readonly System.Collections.Generic.Dictionary<string, (AudioClip Female, AudioClip Male)> radio = new System.Collections.Generic.Dictionary<string, (AudioClip, AudioClip)>();
        readonly System.Collections.Generic.Dictionary<string, AudioClip> shots = new System.Collections.Generic.Dictionary<string, AudioClip>();

        void Awake()
        {
            haloColor = new MaterialPropertyBlock();
            ceramicFragments = new Mesh { name = "Six detached phase plates" };
            var points = new Vector3[24];
            var indices = new int[36];
            for (int i = 0; i < 6; i++)
            {
                var a = Quaternion.Euler(0, i * 60, 0);
                points[i*4] = a * new Vector3(-.26f,0,.98f);
                points[i*4+1] = a * new Vector3(.30f,.04f,1.04f);
                points[i*4+2] = a * new Vector3(.24f,.07f,.88f);
                points[i*4+3] = a * new Vector3(-.20f,.02f,.82f);
                indices[i*6] = i*4; indices[i*6+1] = i*4+1; indices[i*6+2] = i*4+2;
                indices[i*6+3] = i*4; indices[i*6+4] = i*4+2; indices[i*6+5] = i*4+3;
            }
            ceramicFragments.vertices = points;
            ceramicFragments.triangles = indices;
            ceramicFragments.RecalculateBounds();
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            boots = gameObject.AddComponent<AudioSource>();
            boots.playOnAwake = false;
            boots.priority = 84;
            telemetry = gameObject.AddComponent<AudioSource>();
            telemetry.playOnAwake = false;
            telemetry.priority = 24;
            // Shield breaks and eliminations get their own voice so a tick never cuts them and they never cut a tick.
            combatEvent = gameObject.AddComponent<AudioSource>();
            combatEvent.playOnAwake = false;
            combatEvent.priority = 20;
            accent = gameObject.AddComponent<AudioSource>();
            accent.playOnAwake = false;
            accent.priority = 22;
            radioVoice = gameObject.AddComponent<AudioSource>();
            radioVoice.playOnAwake = false;
            radioVoice.spatialBlend = 0;
            radioVoice.priority = 8;
            for (int i = 0; i < firingVoices.Length; i++)
            {
                firingVoices[i] = gameObject.AddComponent<AudioSource>();
                firingVoices[i].playOnAwake = false;
                firingVoices[i].priority = 40;
            }
            atmosphere = gameObject.AddComponent<AudioSource>();
            atmosphere.playOnAwake = false;
            atmosphere.loop = true;
            atmosphere.volume = .17f;
            menuMusic = gameObject.AddComponent<AudioSource>();
            menuMusic.playOnAwake = false;
            menuMusic.loop = true;
            menuMusic.priority = 160;
            menuMusic.volume = 0;
            weaponPickup = Resources.Load<AudioClip>("TRIAS/Audio/weapon-pickup");
            powerPickup = Resources.Load<AudioClip>("TRIAS/Audio/power-pickup");
            for (int i = 0; i < voices.Length; i++)
            {
                var point = new GameObject("Positional audio", typeof(AudioSource), typeof(AudioLowPassFilter));
                point.transform.SetParent(transform, false);
                var voice = voices[i] = point.GetComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 1;
                voice.dopplerLevel = 0;
                voice.rolloffMode = AudioRolloffMode.Linear;
                voice.minDistance = 3;
                voice.maxDistance = 49;
                filters[i] = point.GetComponent<AudioLowPassFilter>();
            }
            pulseCue = EffectPreview.Cue("Pulse", 226, 53, 0.16f, 55);
            riftCue = EffectPreview.Cue("Rift", 510, 46, 0.49f, 82);
            foreach (var key in new[] { "pulse", "scatter", "lance", "arc", "pickup" })
            {
                var sample = Resources.Load<AudioClip>("TRIAS/" + key);
                if (sample != null) shots[key] = sample;
            }
            arrivalCue = EffectPreview.Cue("Re-entry", 191, 773, 0.58f, 97);
            reloadCue = EffectPreview.Cue("Reload", 550, 140, 0.10f, 171);
            foreach (var key in new[] { "contact","cover","flank","retreat","flag","core" })
            {
                var female = Resources.Load<AudioClip>("TRIAS/Radio/" + key + "-female");
                var male = Resources.Load<AudioClip>("TRIAS/Radio/" + key + "-male");
                if (female != null || male != null) radio.Add(key,(female,male));
            }
            foot = Sfx("boot-metal", Trias.Preview.MatchSound.Foley("Boot impact", .115f, 89, 140));
            hurtCue = Sfx("suit-hit", Trias.Preview.MatchSound.Foley("Suit struck", .23f, 74, 250));
            confirm = Sfx("hit-tick", MatchSound.Mechanism("Hit telemetry", .083f, 181, .08f, .61f));
            shield = Sfx("shield-hit", MatchSound.Mechanism("Shield interrupted", .126f, 242, .22f, .76f));
            kill = Sfx("elimination", MatchSound.Mechanism("Elimination confirmed", .166f, 106, .09f, .66f, true));
            infectedGrowl = Sfx("robot-groan", MatchSound.Foley("Infected growl", .44f, 46, 183));
            infectedSpit = Sfx("robot-spray", MatchSound.Discharge("Corrosive spit", .23f, 92, 750, .52f));
            infectedStrike = Sfx("robot-strike", MatchSound.Foley("Infected strike", .23f, 51, 178));
            waveCue = Sfx("wave-inbound", Trias.Preview.MatchSound.Wave("Horde inbound", true));
            clearCue = Sfx("wave-clear", Trias.Preview.MatchSound.Wave("Area clear", false));
            menuClick = Sfx("ui-click", MatchSound.Foley("Console contact", .06f, 490, 1650));
            menuBack = EffectPreview.Cue("Terminal back",420,290,.09f,94);
            menuInvalid = EffectPreview.Cue("Terminal error",400,138,.145f,90);
            menuDeploy = EffectPreview.Cue("Deploy committed",330,710,.18f,96);
            menuResult = Sfx("match-end", MatchSound.Wave("Round completed",false));
            landing = Sfx("landing", MatchSound.Foley("Magnetic boots land", .28f, 61, 118));
            focusedCue = Sfx("scatter-alt", MatchSound.Discharge("Scatter focused", .23f, 103, 720, .38f));
            riftShot = Sfx("rift-discharge", MatchSound.Discharge("Rift discharge", .27f, 69, 288, .68f));
            shieldBreak = Sfx("shield-break", MatchSound.Discharge("Shield fracture", .18f, 390, 2400, .58f));
            dryClick = MatchSound.Foley("Empty chamber", .073f, 230, 2140);
            equipCue = MatchSound.Foley("Weapon seat", .115f, 160, 910);
            soil = Sfx("boot-soil", MatchSound.Foley("Soil footstep", .135f, 62, 440));
            water = Sfx("boot-water", MatchSound.Discharge("Shallow water footstep", .15f, 78, 1330, .25f));
            thruster = Sfx("jump", MatchSound.Foley("Jump kick", .09f, 113, 610));
            dodge = Sfx("dodge", MatchSound.Mechanism("Suit vent", .19f, 88, .79f, .31f));
            airJump = Sfx("air-jump", MatchSound.Mechanism("Thruster kick", .166f, 114, .62f, .43f, true));
            pad = Sfx("launch-pad", MatchSound.Mechanism("Linear launch", .29f, 78, .68f, .48f, true));
            grenadeBlast = Sfx("grenade", MatchSound.Mechanism("Grenade concussion", .36f, 52, .53f, .95f));
            phaseForm = Sfx("echo-form", MatchSound.Mechanism("Echo separation", .19f, 121, .82f, .22f));
            phaseFire = Sfx("echo-fire", MatchSound.Mechanism("Echo activation", .22f, 145, .60f, .61f, true));
            phaseFade = Sfx("echo-fade", MatchSound.Mechanism("Echo decay", .12f, 97, .58f, .05f));
            phaseRupture = Sfx("echo-rupture", MatchSound.Mechanism("Echo rupture", .24f, 156, .82f, .93f, true));
            for (int i = 0; i < factionGlyphs.Length; i++) factionGlyphs[i] = Native.TriasMarkings.Emblem(i);
            factionEntry[0] = EffectPreview.Cue("ION deployment", 590, 990, .28f, 84);
            factionEntry[1] = EffectPreview.Cue("EMBER deployment", 345, 570, .28f, 104);
            factionEntry[2] = EffectPreview.Cue("VIOLET deployment", 510, 355, .28f, 77);
            BuildArsenalAudio();
            nearMissCue = Sfx("near-miss", MatchSound.NearMiss());
            shieldReturnCue = EffectPreview.Cue("Shield online", 430, 890, .19f, 84);
            critical = Sfx("hit-critical", MatchSound.Accent("Critical alignment", .11f, 2600));
            for (int i = 0; i < traces.Length; i++)
            {
                var trace = new GameObject("Pulse trace", typeof(LineRenderer)).GetComponent<LineRenderer>();
                trace.transform.SetParent(transform);
                trace.sharedMaterial = tracerMaterial;
                trace.positionCount = 2;
                trace.numCapVertices = 3;
                trace.shadowCastingMode = ShadowCastingMode.Off;
                trace.enabled = false;
                traces[i] = trace;
            }
            for (int i = 0; i < halos.Length; i++)
            {
                var halo = new GameObject("Re-entry ring", typeof(MeshFilter), typeof(MeshRenderer));
                halo.transform.SetParent(transform);
                haloFilters[i] = halo.GetComponent<MeshFilter>();
                haloFilters[i].sharedMesh = haloMesh;
                var renderer = halo.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = haloMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.enabled = false;
                halos[i] = halo.transform;
                haloRenderers[i] = renderer;
            }
        }

        void Update()
        {
            float time = Time.time;
            bool transmitting = radioVoice.isPlaying;
            rhythmLevel = Mathf.Lerp(rhythmLevel, rhythmTarget, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 1.6f));
            int reports = 0;
            for (int i = 0; i < voices.Length; i++)
                if (voiceIsReport[i] && voices[i].isPlaying) reports++;
            float target = Mathf.Min(1, 2.4f / Mathf.Sqrt(Mathf.Max(1, reports)));
            if (Time.unscaledTime < telemetryUntil) target *= .70f;
            // A shield break or elimination briefly lowers other players' reports and the arena bed (about -4 dB).
            bool ducked = Time.unscaledTime < duckUntil;
            if (ducked) target *= .62f;
            if (transmitting) target *= .72f;
            reportGain = Mathf.Lerp(reportGain, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 18));
            float musicTarget = menuMusicWanted ? musicGain * (transmitting ? .44f : 1f) : 0;
            if (musicTarget > .001f && menuMusic.clip != null && !menuMusic.isPlaying) menuMusic.Play();
            float speed = musicTarget < menuMusic.volume ? 11 : 4;
            menuMusic.volume = Mathf.Lerp(menuMusic.volume,musicTarget,1-Mathf.Exp(-Time.unscaledDeltaTime*speed));
            if (musicTarget == 0 && menuMusic.volume < .001f && menuMusic.isPlaying) menuMusic.Stop();
            float ambienceTarget = ambienceGain * (1 + .19f * rhythmLevel) * (transmitting ? .73f : 1)
                * (menuMusic.isPlaying ? .57f : 1f) * (ducked ? .62f : 1f);
            atmosphere.volume = Mathf.Lerp(atmosphere.volume, ambienceTarget, 1 - Mathf.Exp(-Time.unscaledDeltaTime * (ducked ? 30 : 8)));
            for (int i = 0; i < voices.Length; i++)
                if (voiceIsReport[i] && voices[i].isPlaying) voices[i].volume = voiceGain[i] * reportGain;
            for (int i = 0; i < traces.Length; i++)
            {
                if (!traces[i].enabled) continue;
                float fade = Mathf.Clamp01((traceTimes[i] - time) / traceLifetimes[i]);
                traces[i].enabled = fade > 0;
                traces[i].widthMultiplier = traceWidths[i] * Mathf.Sqrt(fade);
            }
            for (int i = 0; i < halos.Length; i++)
            {
                if (!haloRenderers[i].enabled) continue;
                float progress = Mathf.Clamp01(1f - (haloTimes[i] - time) / haloDuration[i]);
                haloRenderers[i].enabled = progress < 1;
                float travel = haloConverges[i] ? 1f - progress : progress;
                halos[i].localScale = Vector3.one * haloExtent[i] * Mathf.Lerp(.24f, 1, travel);
                if (haloDrift[i] != Vector3.zero)
                {
                    // Controlled separation: fast release that settles, rather than a linear slide.
                    float eased = 1f - (1f - progress) * (1f - progress);
                    halos[i].position = haloOrigin[i] + haloDrift[i] * (eased * haloDuration[i]);
                }
            }
            flash.intensity = pulseLevel * Mathf.Exp(-9f * Mathf.Max(0f, time - flashAt));
        }

        readonly string[] arsenalKeys = { "pulse", "scatter", "lance", "arc", "rift" };
        readonly Dictionary<string,(AudioClip Primary,AudioClip Alternate,AudioClip[] Handling)> arsenalAudio = new();

        // Handling cue order used by ArsenalHandling: reload open, payload in, reload close, equip, dry fire, impact.
        static readonly string[] HandlingCues = { "open", "insert", "close", "equip", "dry", "impact" };

        // ElevenLabs sound design (tools/audio/generate-sfx.mjs, Resources/TRIAS/Audio/Sfx) replaces the procedural
        // clip when present. Each one-shot is level-matched to the RMS of the clip it replaces, so the established
        // mix balance between weapons, feedback and ambience is preserved; the procedural clip stays the fallback.
        public static AudioClip Sfx(string id, AudioClip fallback)
        {
            var clip = Resources.Load<AudioClip>("TRIAS/Audio/Sfx/" + id);
            if (clip == null) return fallback;
            if (fallback == null || clip.loadType != AudioClipLoadType.DecompressOnLoad) return clip;
            static (float Rms, float Peak) Level(AudioClip c, float[] data)
            {
                double sum = 0; float peak = 0;
                foreach (var v in data) { sum += v * v; peak = Mathf.Max(peak, Mathf.Abs(v)); }
                return ((float)System.Math.Sqrt(sum / Mathf.Max(1, data.Length)), peak);
            }
            var source = new float[fallback.samples * fallback.channels];
            var target = new float[clip.samples * clip.channels];
            if (!fallback.GetData(source, 0) || !clip.GetData(target, 0)) return clip;
            var reference = Level(fallback, source);
            var level = Level(clip, target);
            if (level.Rms < 1e-5f || reference.Rms < 1e-5f) return clip;
            float gain = Mathf.Min(Mathf.Clamp(reference.Rms / level.Rms, .2f, 3f), .98f / Mathf.Max(1e-4f, level.Peak));
            for (int i = 0; i < target.Length; i++) target[i] *= gain;
            clip.SetData(target, 0);
            return clip;
        }

        void BuildArsenalAudio()
        {
            foreach (string key in arsenalKeys)
            {
                var handling = new AudioClip[6];
                for (int i = 0; i < handling.Length; i++)
                    handling[i] = Sfx(key + "-" + HandlingCues[i], MatchSound.ArsenalFoley(key,i));
                arsenalAudio.Add(key,(Sfx(key + "-shot", MatchSound.ArsenalShot(key,false)),
                    Sfx(key + "-alt", MatchSound.ArsenalShot(key,true)),handling));
            }
        }

        AudioClip ArsenalHandling(string key, int cue, AudioClip fallback) =>
            key != null && arsenalAudio.TryGetValue(key,out var sounds) ? sounds.Handling[cue] : fallback;

        public void Shot(Vector3 origin, Vector3 end, bool hit, bool local, Color color, string weapon = "pulse", bool sound = true,
            string impactKind = null, float intensity = 1, bool mainPellet = true, bool alternate = false)
        {
            int index = lineIndex++ % traces.Length;
            var trace = traces[index];
            trace.enabled = true;
            trace.widthMultiplier = traceWidths[index] = weapon switch
            {
                "lance" => alternate ? .049f : .024f, "scatter" => alternate ? .082f : .039f,
                "arc" => alternate ? .054f : .040f, "rift" => .125f, _ => alternate ? .067f : .047f
            };
            trace.positionCount = weapon == "arc" && intensity > .15f ? 5 : 2;
            trace.SetPosition(0, origin);
            if (trace.positionCount == 5)
            {
                Vector3 side = Vector3.Cross((end-origin).normalized,Vector3.up) * Mathf.Min(.095f,(end-origin).magnitude*.018f);
                for (int i=1;i<4;i++) trace.SetPosition(i,Vector3.Lerp(origin,end,i*.25f)+side*((i+index)%2==0?1:-1));
            }
            trace.SetPosition(trace.positionCount-1, end);
            trace.startColor = Color.Lerp(Color.white, color, 0.79f);
            trace.endColor = Color.Lerp(color, Color.white, 0.55f);
            traceLifetimes[index] = weapon switch
            {
                "lance" => alternate ? .23f : .165f, "scatter" => alternate ? .105f : .062f,
                "arc" => .068f, _ => local ? .115f : .085f
            };
            traceTimes[index] = Time.time + traceLifetimes[index];
            if (sound && local) FireMuzzle(origin, color, weapon, alternate, intensity, (end-origin).normalized);
            else if (sound) FireWorld(origin, weapon, alternate, false);
            bool surfaceHit = hit && (impactKind is "wall" or "soil" or "water");
            if (mainPellet && surfaceHit)
                Play(ArsenalHandling(weapon,5,null),end,.12f,false);
            if (hit && intensity > .01f)
            {
                bool armor = impactKind == "shield";
                Vector3 outgoing = (origin - end).normalized;
                bool landscape = impactKind == "soil" || impactKind == "water";
                Color impactColor = armor || impactKind == "echo" ? new Color(.47f, .83f, 1f)
                    : impactKind == "soil" ? new Color(.63f, .55f, .36f)
                    : impactKind == "water" ? new Color(.58f, .90f, .92f) : impactKind == "wall" ? Matter
                    : impactKind == "pilot" ? Color.Lerp(color, new Color(1f, .56f, .43f), .35f) : color;
                int count = armor ? 12 : local ? 8 : 5;
                if (weapon == "scatter") count = Mathf.Min(count, 5);
                if (impactFrame != Time.frameCount)
                {
                    impactFrame = Time.frameCount;
                    impactRemaining = 96;
                }
                int shown = Mathf.Min(impactRemaining, Mathf.CeilToInt(count * intensity));
                impactRemaining -= shown;
                if (shown > 0) Emit(impact, end + outgoing * .035f, impactColor, shown, landscape ? 1.15f : .7f);
                if (mainPellet && surfaceHit && intensity > .45f && (weapon == "scatter" || alternate && weapon == "lance"))
                    Ring(end+outgoing*.035f,impactColor,Quaternion.FromToRotation(Vector3.up,outgoing),
                        weapon=="scatter"?.16f:.105f,weapon=="scatter"?.36f:.21f);
                if (armor && mainPellet && intensity > .5f && (local || listener != null && (listener.position - end).sqrMagnitude < 225))
                    Ring(end + outgoing * .075f, impactColor, Quaternion.FromToRotation(Vector3.up, outgoing), .20f, .52f, ceramicFragments);
                if ((impactKind == "pilot" || armor) && mainPellet)
                    BodyImpact(end, outgoing, weapon, alternate, armor, impactColor, intensity);
            }
        }

        // Confirmed impact on a pilot, from the server's end kind ("pilot" or "shield"), never from a prediction.
        // Each instrument leaves its own shape; colour carries health (warm) against shield (ceramic blue), and the
        // spatial impact sound lets everyone nearby hear what struck whom.
        void BodyImpact(Vector3 end, Vector3 outgoing, string weapon, bool alternate, bool armor, Color tint, float intensity)
        {
            var facing = Quaternion.FromToRotation(Vector3.up, outgoing);
            var at = end + outgoing * .06f;
            if (intensity > .3f)
                switch (weapon)
                {
                    case "pulse":
                        // Heartbeat: one tight ring per beat; the triple pulse stacks three, like its muzzle.
                        for (int i = 0; i < (alternate ? 3 : 1); i++) Ring(at + outgoing * (i * .05f), tint, facing, .085f + i * .02f, .19f + i * .05f);
                        break;
                    case "scatter":
                        // Hammer: one heavy pressure plate for the whole salvo, plates pushed back along the shot.
                        Ring(at, tint, facing, .15f, alternate ? .42f : .62f, ceramicFragments, false, -outgoing * 1.3f);
                        break;
                    case "lance":
                        // Needle: the line continues through the target for an instant and a ring closes onto the point.
                        Needle(end, -outgoing, tint);
                        Ring(at, Color.Lerp(tint, Color.white, .5f), facing, .16f, alternate ? .30f : .22f, null, true);
                        break;
                    case "arc":
                        // Storm: small plates at a fresh angle each hit, so sustained fire flickers instead of repeating.
                        Ring(at, tint, facing * Quaternion.Euler(0, Random.Range(0, 60f), 0), .06f, alternate ? .30f : .17f, ceramicFragments);
                        break;
                }
            if (armor && intensity > .3f && weapon != "scatter")
                Ring(at + outgoing * .03f, tint, facing, .11f, .30f, ceramicFragments);
            Play(ArsenalHandling(weapon, 5, null), end, armor ? .12f : .15f, false, armor ? 1.18f : .92f);
        }

        void Needle(Vector3 end, Vector3 forward, Color tint)
        {
            int index = lineIndex++ % traces.Length;
            var trace = traces[index];
            trace.enabled = true;
            trace.positionCount = 2;
            trace.SetPosition(0, end - forward * .12f);
            trace.SetPosition(1, end + forward * .85f);
            trace.startColor = Color.white;
            trace.endColor = tint;
            trace.widthMultiplier = traceWidths[index] = .018f;
            traceLifetimes[index] = .09f;
            traceTimes[index] = Time.time + .09f;
        }

        // Shield depletion at the struck pilot: the stabilisation field loses alignment. Two shells of ceramic
        // plates separate (one pushed away from the shooter, one lifted and turned), with a short blue light. The
        // same break already shows to the shooter as a confirm; nearby players hear it from where it happened.
        internal void ShieldFracture(Vector3 chest, Vector3 from, Color tint, bool local, float intensity)
        {
            var away = Vector3.ProjectOnPlane(chest - from, Vector3.up).normalized;
            if (away.sqrMagnitude < .1f) away = Vector3.forward;
            if (intensity > .01f)
            {
                var facing = Quaternion.FromToRotation(Vector3.up, -away);
                Ring(chest, tint, facing, .30f, .95f * intensity, ceramicFragments, false, away * 1.6f);
                Ring(chest + Vector3.up * .25f, Color.Lerp(tint, Color.white, .4f), facing * Quaternion.Euler(0, 30, 0), .26f, .70f * intensity,
                    ceramicFragments, false, Vector3.up * .9f + away * .5f);
                Emit(impact, chest, tint, Mathf.CeilToInt(14 * intensity), .85f);
                if (listener == null || (listener.position - chest).sqrMagnitude < 900) Illuminate(chest, tint, 2.2f * intensity);
            }
            if (!local) Play(shieldBreak, chest, .26f);
        }

        // Elimination at the moment of the kill: the suit loses spatial cohesion. Three plate layers shear apart at
        // body height, a core flash marks the centre, and an Echo elimination adds the phase shell of the echo.
        // The body still falls; when it settles, Elimination leaves only the faction imprint.
        internal void Collapse(Vector3 position, Color tint, bool local, bool echo, float intensity)
        {
            if (intensity > .01f)
            {
                Emit(impact, position + Vector3.up * .95f, Color.Lerp(Color.white, tint, .45f), Mathf.CeilToInt(10 * intensity), .55f);
                for (int layer = 0; layer < 3; layer++)
                {
                    float lift = (layer - .8f) * .7f;
                    var side = Quaternion.Euler(0, layer * 120 + 15, 0) * Vector3.forward * .35f;
                    Ring(position + Vector3.up * (.42f + layer * .5f), Color.Lerp(Matter, tint, .5f + layer * .15f),
                        Quaternion.Euler(layer * 11 - 11, 23 + layer * 41, layer * 7 - 5), .34f + layer * .04f, (.70f + layer * .16f) * intensity,
                        ceramicFragments, false, new Vector3(side.x, lift, side.z));
                }
                if (echo) Ring(position + Vector3.up * .9f, tint, Quaternion.Euler(28, 40, 0), .38f, 1.15f * intensity, ceramicFragments, true);
                if (listener == null || (listener.position - position).sqrMagnitude < 900) Illuminate(position + Vector3.up, tint, 2.6f * intensity);
            }
            if (!local) Play(echo ? phaseRupture : kill, position + Vector3.up, .22f);
        }

        public void FireMuzzle(Vector3 origin, Color color, string weapon, bool alternate, float intensity, Vector3 direction = default)
        {
            var profile = weapon switch
            {
                "scatter" => (alternate ? 13 : 23, 4.8f, 1.3f),
                "arc" when alternate => (18, 4.4f, 1.06f),
                "lance" when alternate => (16, 5.3f, 1.3f),
                "rift" when alternate => (28, 3.4f, 1.35f),
                "pulse" when alternate => (15, 3.8f, 1.08f),
                "lance" => (9, 3.5f, .68f),
                "arc" => (5, 1.7f, .62f),
                "rift" => (20, 2.8f, 1.15f),
                _ => (9, 2.65f, .95f)
            };
            if (intensity > .01f)
            {
                Emit(muzzle, origin, color, Mathf.CeilToInt(profile.Item1 * intensity), profile.Item3);
                if ((weapon == "rift" || alternate) && intensity > .4f)
                    Emit(impact, origin, Color.Lerp(color, Color.white, .35f), 5, .65f);
                if (direction.sqrMagnitude > .1f && intensity > .4f)
                    ArsenalDischarge(origin,direction,color,weapon,alternate);
                Illuminate(origin, color, profile.Item2 * intensity);
            }
            FireWorld(origin, weapon, alternate, true);
        }

        void ArsenalDischarge(Vector3 origin, Vector3 direction, Color tint, string weapon, bool alternate)
        {
            var plane = Quaternion.FromToRotation(Vector3.up,direction);
            switch (weapon)
            {
                case "pulse" when alternate:
                    for (int i=0;i<3;i++) Ring(origin+direction*(.04f+i*.055f),tint,plane,.10f,.15f-i*.020f);
                    break;
                case "scatter":
                    Ring(origin+direction*.10f,tint,plane,.15f,alternate?.24f:.49f);
                    break;
                case "lance":
                    Ring(origin+direction*.095f,tint,plane,.095f,alternate?.23f:.115f,null,true);
                    break;
                case "arc" when alternate:
                    Ring(origin+direction*.07f,tint,plane,.095f,.28f,ceramicFragments);
                    break;
                case "rift":
                    Ring(origin,tint,plane,alternate?.27f:.19f,alternate?.42f:.29f,ceramicFragments,true);
                    break;
            }
        }

        public void FireWorld(Vector3 origin, string weapon, bool alternate, bool local)
        {
            AudioClip cue = weapon != null && arsenalAudio.TryGetValue(weapon,out var sound) ? (alternate ? sound.Alternate : sound.Primary)
                : alternate && weapon == "scatter" ? focusedCue : weapon == "rift" ? riftShot
                : shots.TryGetValue(weapon, out var sample) ? sample : pulseCue;
            float scale = weapon == "arc" ? .76f : weapon == "scatter" || weapon == "rift" ? 1f : .91f;
            int voiceIndex = firingVoice++ & 3;
            float pitch = new Vector4(.965f, 1.02f, .99f, 1.035f)[voiceIndex];
            if (!local) { Play(cue, origin, .25f * scale, false, pitch, true); return; }
            var voice = firingVoices[voiceIndex];
            voice.Stop();
            voice.pitch = pitch;
            voice.clip = cue;
            voice.volume = .49f * scale * (radioVoice.isPlaying ? .69f : 1);
            voice.Play();
        }

        internal void NearMiss(Vector3 position, float proximity) =>
            Play(nearMissCue, position, Mathf.Lerp(.11f, .22f, proximity));

        public void Detonation(Vector3 position)
        {
            Emit(rift, position, Rift, 62);
            Emit(impact, position, Matter, 16);
            Ring(position, Rift);
            Illuminate(position, Rift, 8.8f);
            Play(riftCue, position, 0.70f);
        }

        public void Blast(Vector3 position, bool grenade, float intensity, bool alternate = false)
        {
            Color color = grenade ? Matter : alternate ? Color.Lerp(Rift, Matter, .64f) : Rift;
            if (intensity > .01f)
            {
                // Rift's glow particles used to cover the struck pilot for ~5 frames; fewer and shorter-lived ones keep
                // the silhouette readable while the converging shell carries the identity.
                Emit(rift, position, color, Mathf.CeilToInt((grenade ? 28 : alternate ? 34 : 22) * intensity), grenade ? .61f : .55f);
                Emit(impact, position, Matter, Mathf.CeilToInt(11 * intensity), 1.2f);
                if (intensity > .30f)
                {
                    if (grenade) Ring(position,color);
                    else
                    {
                        // Anomaly: space folds in before it releases. A shell of plates converges on the point while a
                        // flat ring spreads along the floor, so Rift never reads as an ordinary fireball.
                        Ring(position+Vector3.up*.5f,Color.Lerp(color,Color.white,.25f),Quaternion.Euler(18,0,12),alternate?.34f:.26f,alternate?2.3f:1.6f,ceramicFragments,true);
                        Ring(position+Vector3.up*.085f,color,Quaternion.identity,alternate?.36f:.25f,alternate?1.82f:1.13f,ceramicFragments);
                    }
                }
                // Rift used to light everything within 8.8 m magenta for ~0.2 s, flattening silhouettes; keep a short,
                // weaker pulse (grenades unchanged).
                if (listener == null || (listener.position - position).sqrMagnitude < 380)
                    Illuminate(position, color, (grenade ? 5.4f : alternate ? 3.6f : 3.0f) * intensity);
            }
            Play(grenade ? grenadeBlast : riftCue, position, grenade ? .46f : .57f, false, alternate ? .84f : 1);
        }

        public void OrbitalImpact(Vector3 position)
        {
            Color energy = new Color(1f, .61f, .31f);
            Shot(position + Vector3.up * 14, position, true, false, energy, "rift", false);
            Emit(rift, position, energy, 72);
            Ring(position, energy);
            Illuminate(position + Vector3.up * .6f, energy, 9f);
            Play(riftCue, position, .72f);
        }

        public void Reentry(Vector3 position, Color tint, bool local, int faction = -1, float intensity = 1)
        {
            if (intensity > .01f)
            {
                Emit(arrival, position, tint, Mathf.CeilToInt(12 * intensity));
                if (!local && intensity > .5f)
                    for (int lift = 0; lift < 3; lift++)
                        Ring(position + Vector3.up*(.27f + lift*.54f), Color.Lerp(tint,Matter,.32f),
                            Quaternion.Euler(0,lift*20,0), .32f + lift*.075f, .59f - lift*.034f, ceramicFragments, true);
                if (faction < 0) Ring(position, tint);
                else ProjectFaction(position, tint, faction, .56f, 1.38f);
                if (local) Illuminate(position + Vector3.up, tint, 1.65f * intensity);
            }
            var audible = faction >= 0 && faction < factionEntry.Length ? factionEntry[faction] : arrivalCue;
            Play(audible, position, local ? .48f : .30f, local);
        }

        public void Pickup(Vector3 position, Color tint, bool local, bool? weapon = null, float intensity = 1)
        {
            if (intensity > .01f)
            {
                Emit(arrival, position, tint, Mathf.CeilToInt(17*intensity));
                Ring(position, tint);
            }
            var cue = weapon == true ? weaponPickup : weapon == false ? powerPickup : null;
            if (cue == null) cue = shots.TryGetValue("pickup", out var sample) ? sample : reloadCue;
            Play(cue, position, local ? .56f : .28f, local);
        }

        public void Launch(Vector3 position, Color tint, bool local = true)
        {
            Emit(arrival, position, tint, 18);
            Ring(position, tint);
            Play(reloadCue, position, 0.24f, local);
        }

        public void Reload(Vector3 position, bool close, string weapon = null)
        {
            var cue = ArsenalHandling(weapon,close?2:0,close?equipCue:reloadCue);
            Play(cue, position, close ? .24f : .21f, true);
        }
        public void ReloadSeat(string weapon)
        {
            var cue = ArsenalHandling(weapon,1,equipCue);
            Play(cue, Vector3.zero, .16f, true);
        }
        public void Equip(string weapon) => Play(ArsenalHandling(weapon,3,equipCue), Vector3.zero, .22f, true);
        public void DryFire(string weapon = null) => Play(ArsenalHandling(weapon,4,dryClick), Vector3.zero, .27f, true);
        public void Footstep(Vector3 position, bool local, bool damp)
            => Footstep(position, local, damp ? 1 : 0);

        public void Footstep(Vector3 position, bool local, int surface, bool crouch = false)
        {
            float pitch = .91f + (stepCount++ % 4) * .065f;
            var clip = surface == 2 ? water : surface == 1 ? soil : foot;
            float gain = (local ? .24f : .27f) * (crouch ? .52f : 1);
            if (local)
            {
                boots.pitch = pitch;
                boots.PlayOneShot(clip, gain);
            }
            else Play(clip, position, gain, false, pitch);
        }

        internal void InfectedAttack(Vector3 at, string variant, string stage, float intensity)
        {
            bool spit = variant == "spitter", stone = variant == "thrower";
            if (stage == "windup")
            {
                Play(infectedGrowl, at, .37f, false, spit ? 1.24f : stone || variant == "crusher" ? .79f : 1);
                return;
            }
            if (stage == "release")
            {
                if (spit) Play(infectedSpit, at, .39f);
                return;
            }
            Play(spit ? infectedSpit : infectedStrike, at, spit ? .39f : .49f, false, spit ? .83f : 1);
            if (intensity > .11f)
                Emit(impact, at, Native.Catalog.Tint(spit ? "#b0c479" : stone ? "#baa180" : "#e4c4a4"),
                    Mathf.CeilToInt((spit || stone ? 11 : 6) * intensity), spit ? 1.05f : .73f);
        }

        public void DistantMuzzle(Vector3 at, Color tint, float intensity, string weapon = null,
            bool alternate = false, Vector3 direction = default)
        {
            if (intensity <= .08f || listener == null || (listener.position-at).sqrMagnitude >= 1250) return;
            Emit(muzzle,at,tint,Mathf.CeilToInt(intensity*(weapon=="scatter"?7:4)),.45f);
            if (direction.sqrMagnitude > .5f && intensity > .5f && (listener.position-at).sqrMagnitude < 400)
                ArsenalDischarge(at,direction,tint,weapon,alternate);
        }

        internal void Motion(Vector3 position, Color tint, Native.MotionCue cue, bool local, float intensity, int faction = -1)
        {
            int particles = cue == Native.MotionCue.Launch ? 19 : cue == Native.MotionCue.Double ? 13 : cue == Native.MotionCue.Dodge ? 8 : 0;
            if (particles > 0 && intensity > 0)
                Emit(arrival, position, tint, Mathf.CeilToInt(particles * intensity));
            if (cue == Native.MotionCue.Launch && intensity > .25f) Ring(position, tint);
            if (cue == Native.MotionCue.Dodge && faction >= 0 && intensity > .3f)
                ProjectFaction(position, tint, faction, .24f, .74f);
            var sound = cue == Native.MotionCue.Launch ? pad : cue == Native.MotionCue.Double ? airJump
                : cue == Native.MotionCue.Dodge ? dodge : thruster;
            Play(sound, position, cue == Native.MotionCue.Jump ? .14f : .26f, local);
        }

        // Confirmation routing. Ticks (health or shield hit) share one voice and only merge within 40 ms, the length of
        // one salvo (Scatter pellets, Arc); shield breaks and eliminations use their own voice and duck the bed. A
        // critical (server headshot) adds a high accent on a third voice.
        public void Confirm(bool armor, bool lethal, bool broken = false, bool criticalHit = false)
        {
            if (criticalHit) { accent.Stop(); accent.clip = critical; accent.volume = .30f; accent.Play(); }
            if (!lethal && !broken) { Telemetry(armor ? shield : confirm, .24f, 1); return; }
            float now = Time.unscaledTime;
            if (now < eventUntil && !lethal) { Counters.TelemetryDropped++; return; }
            Counters.TelemetryPlayed++;
            combatEvent.Stop();
            combatEvent.clip = lethal ? kill : shieldBreak;
            combatEvent.volume = (lethal ? .34f : .32f) * (radioVoice.isPlaying ? .74f : 1);
            combatEvent.Play();
            eventUntil = now + .12f;
            duckUntil = now + .22f;
        }
        public void Hurt(bool armor, bool broken = false) =>
            Telemetry(broken ? shieldBreak : armor ? shield : hurtCue, broken ? .33f : armor ? .19f : .29f, broken ? 3 : 2);
        internal void ShieldReturn() => Telemetry(shieldReturnCue, .17f, 1);

        // Playtest counters for the combat lab (TriasClient.CombatLab); they only count.
        internal sealed class MixCounters { internal int TelemetryPlayed, TelemetryDropped, VoicesPeak, VoicesStolen, VoicesRejected; }
        internal static MixCounters Counters = new MixCounters();

        void Telemetry(AudioClip cue, float gain, int rank)
        {
            float now = Time.unscaledTime;
            if (now < telemetryUntil && rank <= telemetryRank) { Counters.TelemetryDropped++; return; }
            Counters.TelemetryPlayed++;
            telemetry.Stop();
            telemetry.clip = cue;
            telemetry.volume = gain * (radioVoice.isPlaying ? .74f : 1);
            telemetry.Play();
            telemetryRank = rank;
            // Ticks hold the voice for 40 ms (one salvo); hurt and shield cues for most of their length.
            telemetryUntil = now + (rank <= 1 ? .04f : Mathf.Min(.16f, cue.length * .8f));
        }

        public void Phase(Vector3 at, Color tint, string action, bool local, float intensity)
        {
            bool rupture = action == "rupture", firing = action == "fire";
            if (intensity > .01f)
            {
                bool forming = action == "form";
                int count = rupture ? 7 : firing ? 10 : forming ? 8 : 4;
                Emit(impact, at + Vector3.up * .86f, tint, Mathf.CeilToInt(count * intensity), rupture ? .95f : .60f);
                if (rupture && intensity > .5f)
                {
                    // A ruptured echo splits into two shells pushed apart sideways, not a particle star.
                    var side = listener != null ? Vector3.Cross(Vector3.up, at - listener.position).normalized : Vector3.right;
                    for (int half = -1; half <= 1; half += 2)
                        Ring(at + Vector3.up*(.9f + half*.18f), tint, Quaternion.Euler(half*28, 30 + half*50, half*12), .5f, 1.0f,
                            ceramicFragments, false, side*half*.9f + Vector3.up*.25f);
                }
                else if (intensity > .5f)
                {
                    float height = rupture ? .97f : firing ? 1.16f : .63f;
                    Ring(at + Vector3.up*height, tint, Quaternion.Euler(rupture ? 32 : 0,firing ? 30 : 0,0),
                        rupture ? .39f : firing ? .17f : .29f, rupture ? 1.05f : firing ? .56f : .72f, ceramicFragments, forming);
                }
            }
            var cue = rupture ? phaseRupture : firing ? phaseFire : action == "form" ? phaseForm : phaseFade;
            Play(cue, at + Vector3.up * .8f, rupture ? .35f : firing ? .24f : .18f, local);
        }

        internal void EchoRecall(Vector3 from, Vector3 to, Color tint, bool local, float intensity)
        {
            if (intensity > .01f)
            {
                Emit(impact, from + Vector3.up * .65f, tint, Mathf.CeilToInt(11 * intensity), .7f);
                Emit(impact, to + Vector3.up * .46f, tint, Mathf.CeilToInt(17 * intensity), .83f);
                Ring(from + Vector3.up * .06f, tint, Quaternion.identity, .26f, 1.24f);
                Ring(to + Vector3.up * .06f, tint, Quaternion.identity, .42f, 1.76f);
            }
            Play(phaseForm, to + Vector3.up * .55f, local ? .3f : .22f, local);
        }

        internal void SurfacePulse(Vector3 at, Color tint, bool pad, float intensity, bool explosive)
        {
            if (intensity <= .01f) return;
            tint.a = intensity;
            Ring(at, tint, Quaternion.identity, pad ? .41f : .55f, pad ? 2.25f : explosive ? 1.85f : .92f);
            if (pad || explosive) Emit(impact, at, tint, Mathf.CeilToInt(7 * intensity), .48f);
        }

        public void Flow(int tier, float intensity)
        {
            if (tier < 2) return;
            Telemetry(tier >= 4 ? clearCue : airJump, intensity * (.11f + tier * .026f), 1);
        }
        public void Wave(bool coming) => Play(coming ? waveCue : clearCue, Vector3.zero, coming ? .27f : .24f, true);
        public void InterfaceClick() => Play(menuClick, Vector3.zero, .14f, true);
        internal void InterfaceTone(string action, int faction = 0)
        {
            var cue = action switch
            {
                "back" => menuBack, "invalid" => menuInvalid, "deploy" => menuDeploy,
                "result" => menuResult, "select" or "faction" => equipCue, _ => menuClick
            };
            Play(cue,Vector3.zero,action == "result" ? .21f : .16f,true,action == "faction" ? 1f+(faction-1)*.14f : 1f);
        }
        internal bool BotRadio(string key, bool male, float volume, bool preview = false)
        {
            if (volume <= .01f || !preview && radioVoice.isPlaying || !radio.TryGetValue(key,out var voices)) return false;
            var clip = male ? voices.Male ?? voices.Female : voices.Female ?? voices.Male;
            if (clip == null) return false;
            radioVoice.Stop();
            radioVoice.clip = clip;
            radioVoice.volume = volume * .56f;
            radioVoice.Play();
            return true;
        }

        public void Land(Vector3 position, float force, int surface = 0) =>
            Play(surface == 2 ? water : surface == 1 ? soil : landing, position, .12f + force * .26f, true);
        public void AmbienceMix(float volume, bool playing)
        {
            ambienceGain = .22f * Mathf.Clamp01(volume) * (playing ? 1 : .50f);
        }

        internal void MusicMix(float volume) => musicGain = .67f * Mathf.Clamp01(volume) * Mathf.Clamp01(volume);

        internal void MixArenaRhythm(float level) => rhythmTarget = Mathf.Clamp01(level);
        internal void StopAtmosphere()
        {
            atmosphere.Stop();
            menuMusicWanted = false;
        }

        public void SetAtmosphere(string arena)
        {
            menuMusicWanted = arena == "hangar";
            if (menuMusicWanted && menuMusic.clip == null)
                menuMusic.clip = Resources.Load<AudioClip>("TRIAS/Audio/hangar-loop");
            if (!beds.TryGetValue(arena, out var bed))
            {
                bed = Sfx("amb-" + arena, null) ?? MatchSound.Ambience(arena);
                beds.Add(arena, bed);
            }
            if (atmosphere.clip != bed) atmosphere.clip = bed;
            if (!atmosphere.isPlaying) atmosphere.Play();
        }

        public void ClearTransient()
        {
            if (speaker == null) return;
            foreach (var trace in traces) trace.enabled = false;
            foreach (var halo in haloRenderers) halo.enabled = false;
            foreach (var emitter in new[] { muzzle, impact, rift, arrival }) emitter.Clear();
            speaker.Stop();
            boots.Stop();
            telemetry.Stop();
            radioVoice.Stop();
            telemetryUntil = 0;
            reportGain = 1;
            System.Array.Clear(voiceIsReport, 0, voiceIsReport.Length);
            foreach (var voice in firingVoices) voice.Stop();
            atmosphere.Stop();
            menuMusic.Stop();
            menuMusic.volume = 0;
            menuMusicWanted = false;
            rhythmLevel = rhythmTarget = 0;
            foreach (var voice in voices) voice.Stop();
            pulseLevel = 0;
        }

        public void Elimination(Vector3 position, Color tint, float intensity = 1)
        {
            if (intensity <= .01f) return;
            // Phase fracture: the suit's shell shears into three detached plate layers at body height.
            // The upper layers lift and twist away, the lowest settles, so the event reads as a body
            // coming apart out of phase rather than a spark burst. A faction imprint stays on the floor.
            // The plate layers now separate at the kill itself (Collapse); the settled body leaves a low dissipation
            // and the faction imprint on the floor.
            Emit(impact, position + Vector3.up*.25f, Color.Lerp(Matter, tint, .28f), Mathf.CeilToInt(5*intensity), .6f);
            Ring(position + Vector3.up*.05f, tint, Quaternion.identity, .8f, 1.45f*intensity);
        }

        void Ring(Vector3 position, Color tint)
            => Ring(position + Vector3.up * .058f, tint, Quaternion.identity, .58f, 2.15f);

        void ProjectFaction(Vector3 position, Color tint, int faction, float life, float extent)
            => Ring(position + Vector3.up*.067f,tint,Quaternion.Euler(-90,0,0),life,extent,factionGlyphs[faction]);

        void Ring(Vector3 position, Color tint, Quaternion rotation, float lifetime, float extent, Mesh shape = null, bool converge = false,
            Vector3 drift = default)
        {
            int i = ringIndex++ % halos.Length;
            haloDrift[i] = drift;
            haloOrigin[i] = position;
            haloFilters[i].sharedMesh = shape == null ? haloMesh : shape;
            halos[i].SetPositionAndRotation(position, rotation);
            haloConverges[i] = converge;
            halos[i].localScale = Vector3.one * extent * (converge ? 1f : .24f);
            haloColor.SetColor("_Color", tint);
            haloRenderers[i].SetPropertyBlock(haloColor);
            haloRenderers[i].enabled = true;
            haloDuration[i] = lifetime;
            haloExtent[i] = extent;
            haloTimes[i] = Time.time + lifetime;
        }

        static void Emit(ParticleSystem system, Vector3 at, Color tint, int count, float lifetimeScale = 0)
        {
            var emission = new ParticleSystem.EmitParams { position = at, startColor = tint, applyShapeToPosition = true };
            if (lifetimeScale > 0) emission.startLifetime = system.main.startLifetime.constantMax * lifetimeScale;
            system.Emit(emission, count);
        }

        void Illuminate(Vector3 position, Color tint, float amount)
        {
            flash.transform.position = position;
            flash.color = tint;
            flash.intensity = amount;
            flashAt = Time.time;
            pulseLevel = amount;
        }

        void Play(AudioClip cue, Vector3 position, float gain, bool local = false, float pitch = 1, bool report = false)
        {
            if (cue == null) return;
            if (local || listener == null) { speaker.PlayOneShot(cue, gain); return; }
            float distance = Vector3.Distance(listener.position, position);
            if (distance >= 48) return;
            bool blocked = distance > 2 && Physics.Linecast(listener.position, position, Native.TriasWorld.TerrainMask, QueryTriggerInteraction.Ignore);
            float priority = gain * (1f - distance / 49f) * (blocked ? .62f : 1f);
            // Reserve the first six voices for footsteps, detonations and objective cues.
            int first = report ? 6 : 0;
            int slot = first;
            for (int i = first; i < voices.Length; i++)
            {
                if (!voices[i].isPlaying) { slot = i; break; }
                if (voicePriority[i] < voicePriority[slot]) slot = i;
            }
            var voice = voices[slot];
            if (voice.isPlaying && voicePriority[slot] > priority) { Counters.VoicesRejected++; return; }
            if (voice.isPlaying) Counters.VoicesStolen++;
            voice.Stop();
            voice.transform.position = position;
            voice.clip = cue;
            voiceIsReport[slot] = report;
            voiceGain[slot] = gain * (blocked ? .60f : 1);
            voice.volume = voiceGain[slot] * (report ? reportGain : 1);
            voice.priority = report ? 148 : 106;
            voice.pitch = pitch;
            filters[slot].cutoffFrequency = blocked ? 1450 : 22000;
            voicePriority[slot] = priority;
            voice.Play();
            int playing = 0;
            for (int i = 0; i < voices.Length; i++) if (voices[i].isPlaying) playing++;
            Counters.VoicesPeak = Mathf.Max(Counters.VoicesPeak, playing);
        }

        void OnDestroy()
        {
            foreach (var bed in beds.Values) Destroy(bed);
            foreach (var sound in arsenalAudio.Values)
            {
                Destroy(sound.Primary);
                Destroy(sound.Alternate);
                foreach (var clip in sound.Handling) Destroy(clip);
            }
            if (ceramicFragments != null) Destroy(ceramicFragments);
            foreach (var mesh in factionGlyphs) if (mesh != null) Destroy(mesh);
            foreach (var cue in factionEntry) if (cue != null) Destroy(cue);
            foreach (var cue in new[] { pulseCue, riftCue, arrivalCue, reloadCue, foot, hurtCue, confirm, shield, kill, waveCue, clearCue,
                menuClick, menuBack, menuInvalid, menuDeploy, menuResult, landing, focusedCue, riftShot, shieldBreak, dryClick, equipCue, soil, water, thruster, dodge, airJump, pad,
                phaseForm, phaseFire, phaseFade, phaseRupture, nearMissCue, shieldReturnCue })
                if (cue != null) Destroy(cue);
        }
    }
}
