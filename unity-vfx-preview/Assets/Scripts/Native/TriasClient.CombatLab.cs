using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Trias.Native
{
    // Combat laboratory for unattended playtests against the Game Feel Lab server (tools/game-feel-lab.mjs).
    // All of it is off unless a flag is given; every outcome it logs comes from the server's own events.
    //   -trias-lab                  joins the Feel Lab at ws://127.0.0.1:3035 (development builds only)
    //   -trias-combat-drill <csv>   drives a fixed sequence through the normal trigger path: each weapon fires
    //                               primary and alternate at the shield, kinetic and moving targets, Lance aims at
    //                               the head once, and every weapon fires once from a Combat Echo. One CSV line per
    //                               event: fire, confirmed body/shield hit, shield break, headshot, kill, echo hit,
    //                               the delayed elimination effect, and confirmation sounds the mixer dropped
    //   -trias-combat-burst <dir>   saves a strip of frames at the first body hit, shield break and kill per weapon
    //   -trias-audio <wav>          records the listener's mix (16-bit stereo) for the whole run
    public sealed partial class TriasClient
    {
        string combatLogPath, combatBurstPath, audioPath;
        bool labRequested, labRequestSent, drillClick, drillAlt;
        readonly StringBuilder combatLog = new(1 << 14);
        readonly HashSet<string> combatBursts = new();
        float drillStarted = -1, drillEchoDue = -1, drillLastDodge = -10;
        int drillStep = -1;
        string drillWeapon = "pulse";
        static readonly string[] DrillTargets = { "Štítový terč", "Kinetický terč", "Pohyblivý terč" };

        // Step list: weapon, target index, alternate, aim at head, fire from echo. 3 s each.
        static readonly (string Weapon, int Target, bool Alt, bool Head, bool Echo)[] DrillSteps = BuildDrill();

        static (string, int, bool, bool, bool)[] BuildDrill()
        {
            var steps = new List<(string, int, bool, bool, bool)>();
            foreach (var weapon in new[] { "pulse", "scatter", "lance", "arc", "rift" })
            {
                steps.Add((weapon, 0, false, false, false));
                steps.Add((weapon, 1, false, false, false));
                steps.Add((weapon, 2, false, false, false));
                steps.Add((weapon, 0, true, false, false));
                steps.Add((weapon, 1, true, false, false));
                if (weapon == "lance") steps.Add((weapon, 1, false, true, false));
                steps.Add((weapon, 1, false, false, true));
            }
            return steps.ToArray();
        }

        const float DrillStepSeconds = 3;

        void InitCombatLab(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "-trias-combat-drill") combatLogPath = args[i + 1];
                else if (args[i] == "-trias-combat-burst") combatBurstPath = args[i + 1];
                else if (args[i] == "-trias-audio") audioPath = args[i + 1];
            }
            if (Array.IndexOf(args, "-trias-lab") >= 0) labRequested = true;
            if (combatBurstPath != null) Directory.CreateDirectory(combatBurstPath);
            if (combatLogPath != null) File.WriteAllText(combatLogPath, "t_s,step,weapon,alt,event,target,value,detail\n");
            if (audioPath != null) AudioTap.Begin(audioPath);
            Preview.RelayEffects.Counters = new Preview.RelayEffects.MixCounters();
        }

        void UpdateCombatLab(float now)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (labRequested && !labRequestSent && socket == null && catalog != null && Time.frameCount > 30)
            {
                labRequestSent = true;
                JoinFeelLab();
            }
#endif
            drillClick = drillAlt = false;
            if (combatLogPath == null || own == null || world == null) return;
            if (own[6].Int <= 0) { drillStarted = -1; return; }
            if (!captured && Application.isFocused) Capture(true);
            // Start 2.5 s after spawning so target avatars have been placed by a few snapshots.
            if (drillStarted < 0) drillStarted = now + 2.5f;
            if (now < drillStarted) return;
            int step = (int)((now - drillStarted) / DrillStepSeconds);
            if (step >= DrillSteps.Length) { drillStep = -1; return; }
            var plan = DrillSteps[step];
            float local = now - drillStarted - step * DrillStepSeconds;
            if (step != drillStep)
            {
                drillStep = step;
                drillWeapon = plan.Weapon;
                if (own[9].Text != plan.Weapon) requestedWeapon = plan.Weapon;
                drillEchoDue = -1;
                CombatEvent(now, "step", DrillTargets[plan.Target], plan.Echo ? 1 : plan.Head ? 2 : 0, plan.Alt ? "alt" : "primary");
            }
            Avatar target = null;
            foreach (var actor in pilots.Values)
                if (actor.Row[1].Text == DrillTargets[plan.Target] && actor.Row[6].Int > 0) { target = actor; break; }
            if (target == null) return;
            Vector3 aimAt = target.Position + Vector3.up * (plan.Head ? 1.62f : 1.18f);
            Vector3 to = aimAt - view.transform.position;
            yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            // Reload whenever the next shot of this step would not fit in the magazine.
            string held = own[9].Text ?? "pulse";
            int need = plan.Alt && fireProfiles.TryGetValue(held, out var profile) ? Mathf.Max(1, profile.AltCost) : 1;
            if (fireProfiles.ContainsKey(held) && VisibleAmmo(held) < need && (own[2].Int & 64) == 0 && now >= reloadPreviewUntil) queuedButtons |= 1 << 4;
            if (local < .45f || own[9].Text != plan.Weapon) return;
            if (plan.Echo)
            {
                // Dodge sideways to leave an echo, then fire from it once it exists.
                if (activeEcho == 0 && now - drillLastDodge > 1.2f) { queuedButtons |= 1 << 6; drillLastDodge = now; drillEchoDue = now + .45f; }
                if (drillEchoDue > 0 && now >= drillEchoDue && activeEcho != 0 && now >= echoAwaitUntil)
                {
                    // The echo fires from where it stands, so aim from there.
                    if (echoes.TryGetValue(activeEcho, out var echoArt))
                    {
                        Vector3 fromEcho = aimAt - (echoArt.Position + Vector3.up * 1.5f);
                        yaw = Mathf.Atan2(fromEcho.x, fromEcho.z) * Mathf.Rad2Deg;
                        pitch = -Mathf.Atan2(fromEcho.y, new Vector2(fromEcho.x, fromEcho.z).magnitude) * Mathf.Rad2Deg;
                    }
                    SendEcho(false);
                    CombatEvent(now, "echo-fire", target.Row[1].Text, 0, "");
                    drillEchoDue = now + 1.1f;
                }
                return;
            }
            if (plan.Alt) drillAlt = true; else drillClick = true;
        }

        void CombatEvent(float now, string kind, string target, float value, string detail)
        {
            if (combatLogPath == null) return;
            var plan = drillStep >= 0 ? DrillSteps[drillStep] : default;
            combatLog.AppendFormat(CultureInfo.InvariantCulture, "{0:F3},{1},{2},{3},{4},{5},{6:F1},{7}\n",
                now, drillStep, own != null ? own[9].Text ?? "-" : "-", plan.Alt ? 1 : 0, kind, target ?? "-", value, detail);
            if (combatLog.Length > 8000) FlushCombatLog();
        }

        void FlushCombatLog()
        {
            if (combatLogPath == null || combatLog.Length == 0) return;
            var counters = Preview.RelayEffects.Counters;
            combatLog.AppendFormat(CultureInfo.InvariantCulture, "{0:F3},{1},-,0,mix,-,{2},played={3} dropped={4} voices_peak={5} stolen={6} rejected={7}\n",
                Time.unscaledTime, drillStep, counters.TelemetryDropped, counters.TelemetryPlayed, counters.TelemetryDropped,
                counters.VoicesPeak, counters.VoicesStolen, counters.VoicesRejected);
            counters.VoicesPeak = counters.TelemetryPlayed = counters.TelemetryDropped = counters.VoicesStolen = counters.VoicesRejected = 0;
            File.AppendAllText(combatLogPath, combatLog.ToString());
            combatLog.Clear();
        }

        // Authoritative outcome of one of our shots, from the server's shot or burst event.
        void NoteCombatHit(WireValue strike, string type, bool echoShot, float now)
        {
            if (combatLogPath == null) return;
            string target = strike["id"].Text != null && pilots.TryGetValue(strike["id"].Text, out var actor) ? actor.Row[1].Text : "-";
            string kind = strike["eliminated"].Bool ? "kill" : strike["shieldBreak"].Bool ? "shield-break" : strike["absorbed"].Int > 0 ? "shield-hit" : "body-hit";
            float damage = strike["health"].Int + strike["absorbed"].Int;
            CombatEvent(now, kind, target, damage, (type == "burst" ? "splash" : "direct") + (echoShot ? " echo" : "") + (strike["headshot"].Bool ? " head" : "")
                + FormattableString.Invariant($" confirm_ms={confirmationMs:F0}"));
            if (strike["headshot"].Bool) CombatEvent(now, "headshot", target, damage, "");
            string burstKey = (own[9].Text ?? "-") + "-" + kind;
            if (combatBurstPath != null && burstIndex < 0 && (kind == "kill" || kind == "shield-break" || kind == "body-hit") && combatBursts.Add(burstKey))
            {
                burstName = burstKey;
                StartCoroutine(Burst(combatBurstPath, kind == "kill" ? 5 : 1));
            }
        }

        void NoteEliminationEffect(float delay)
        {
            if (combatLogPath != null) CombatEvent(Time.unscaledTime, "elimination-fx", "-", delay * 1000, "ms after kill event");
        }

        void FinishCombatLab()
        {
            FlushCombatLog();
            AudioTap.Finish();
        }
    }

    // Listener tap: records the final mix so the combat audio hierarchy can be measured offline.
    sealed class AudioTap : MonoBehaviour
    {
        static string path;
        static AudioTap instance;
        readonly List<short> samples = new(48000 * 2 * 120);
        int channels = 2;
        internal static double StartedAt;
        readonly object gate = new();

        internal static void Begin(string file) { path = file; }

        internal static void Attach(AudioListener listener)
        {
            if (path == null || instance != null || listener == null) return;
            instance = listener.gameObject.AddComponent<AudioTap>();
            StartedAt = Time.unscaledTimeAsDouble;
        }

        void OnAudioFilterRead(float[] data, int count)
        {
            channels = count;
            lock (gate)
                for (int i = 0; i < data.Length; i++) samples.Add((short)(Mathf.Clamp(data[i], -1, 1) * 32767));
        }

        internal static void Finish()
        {
            if (instance == null || path == null) return;
            short[] copy;
            lock (instance.gate) copy = instance.samples.ToArray();
            int rate = AudioSettings.outputSampleRate, channels = instance.channels;
            using var stream = new BinaryWriter(File.Create(path));
            stream.Write(Encoding.ASCII.GetBytes("RIFF")); stream.Write(36 + copy.Length * 2); stream.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            stream.Write(16); stream.Write((short)1); stream.Write((short)channels); stream.Write(rate); stream.Write(rate * channels * 2);
            stream.Write((short)(channels * 2)); stream.Write((short)16); stream.Write(Encoding.ASCII.GetBytes("data")); stream.Write(copy.Length * 2);
            foreach (var sample in copy) stream.Write(sample);
            File.WriteAllText(path + ".txt", FormattableString.Invariant($"started_at_unscaled_s={StartedAt:F3} rate={rate} channels={channels}\n"));
            path = null;
        }
    }
}
