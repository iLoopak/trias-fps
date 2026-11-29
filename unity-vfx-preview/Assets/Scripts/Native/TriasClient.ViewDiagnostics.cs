using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Trias.Native
{
    // Visual stability probes for unattended playtests. All of them are off unless a flag is given:
    //   -trias-sweep              repeats a fixed 24 s camera sequence while alive (still, rapid yaw, strafe
    //                             with fire, rapid pitch, tracking with strafe and fire, sprint/jump/dodge) and
    //                             writes per-phase crosshair and camera statistics into the frame log
    //   -trias-clean-view         diagnostic baseline: no cosmetic camera motion, weapon sway or inertia,
    //                             no dynamic FOV and no atmosphere (bloom, fog, shafts); occlusion stays
    //   -trias-fps <n>            disables vsync and caps the frame rate at n
    //   -trias-burst <dir>        saves 8 consecutive frames (central 960 × 540) from the middle of rotate, strafe, track, run and the drive phases
    //   -trias-sweep-echo         a 12 s cycle of "still" and "echo" (the run movement); after each dodge it fires from the Combat
    //                             Echo and, when the server allows recall (TRIAS_ECHO_RECALL=1), swaps to it
    //   -trias-sweep-vehicle      the sweep walks to the nearest free vehicle and boards it ("board"), then drives
    //                             "drive" (throttle), "drive-turn" (steer with a turning aim) and "drive-boost"
    //   -trias-window <mode>      windowed | borderless | exclusive | maximized; the fullscreen modes use the
    //                             display's native resolution (on macOS "maximized" is native fullscreen in its
    //                             own Space and "exclusive" is not supported, so the log records what Unity chose)
    //   -trias-window-scale <f>   renders the fullscreen modes at f × the native size (0.5 ≈ the 1600 × 900 window's
    //                             pixel count on a 2940 × 1846 display), so a mode comparison does not change GPU load
    //   -trias-frame-trace <csv>  one line per frame: delta time, phase, focus, GC, and FrameTimingManager's
    //                             main / present wait / render / GPU times plus the present-to-present interval
    public sealed partial class TriasClient
    {
        bool sweep, cleanView, sweepTrigger, sweepEcho, sweepVehicle, echoSwapNext;
        float echoDue = -1, boardPress;
        int echoFired, echoSwapped;
        Vector3 lastCamera = new(float.NaN, 0, 0); float lastCameraSpeed = -1;
        Vector3 lastHullInView = new(float.NaN, 0, 0);
        int fpsTarget = -1;
        string burstPath, sweepPhase = "play", windowRequest, frameTracePath;
        bool windowApplied; float windowScale = 1;
        readonly System.Text.StringBuilder frameTrace = new(1 << 16);
        readonly FrameTiming[] traceTimings = new FrameTiming[1];
        ulong lastTracedFrame, lastPresentCalled;
        float sweepStarted = -1, sweepFirst = -1, sweepYaw, sweepPitch;

        sealed class PhaseStats
        {
            internal readonly List<float> Offset = new(), Jump = new(), Lag = new();
            internal float Roll, FovMin = 999, FovMax, ReticleRange, CameraJudder, CameraSpeed;
            internal int CameraSamples, HullSamples;
            internal float HullJudder;
            internal readonly List<float> HullJump = new();
            internal int Frames;
        }

        readonly Dictionary<string, PhaseStats> phaseStats = new();
        Vector2 lastReticle = new(float.NaN, float.NaN);
        int viewCorrections; float viewCorrectionSum, viewCorrectionMax;

        // Burst capture of consecutive frames: read back into preallocated textures and encode afterwards,
        // so the captured frames are as close as practical to uninterrupted play.
        readonly HashSet<string> burstTaken = new();
        Texture2D[] burstFrames;
        readonly float[] burstDt = new float[8];
        readonly Vector2[] burstReticle = new Vector2[8];
        int burstIndex = -1; string burstName;

        void InitViewDiagnostics(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "-trias-fps" && int.TryParse(args[i + 1], out var fps)) fpsTarget = fps;
                else if (args[i] == "-trias-burst") burstPath = args[i + 1];
                else if (args[i] == "-trias-window") windowRequest = args[i + 1];
                else if (args[i] == "-trias-frame-trace") frameTracePath = args[i + 1];
                else if (args[i] == "-trias-window-scale" && float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ws)) windowScale = Mathf.Clamp(ws, .25f, 1);
            }
            if (frameTracePath != null) File.WriteAllText(frameTracePath, "t_s,dt_ms,phase,focused,gc,main_ms,wait_ms,render_ms,gpu_ms,present_interval_ms,sync\n");
            if (Array.IndexOf(args, "-trias-sweep") >= 0) sweep = true;
            if (Array.IndexOf(args, "-trias-clean-view") >= 0) cleanView = true;
            if (Array.IndexOf(args, "-trias-sweep-echo") >= 0) sweep = sweepEcho = true;
            if (Array.IndexOf(args, "-trias-sweep-vehicle") >= 0) sweep = sweepVehicle = true;
            if (burstPath != null) Directory.CreateDirectory(burstPath);
        }

        // Window mode for frame pacing comparisons, applied once the first frame has run.
        void ApplyWindowRequest()
        {
            if (windowRequest == null || windowApplied || Time.frameCount < 2) return;
            windowApplied = true;
            var native = Screen.mainWindowDisplayInfo;
            int width = Mathf.RoundToInt(native.width * windowScale), height = Mathf.RoundToInt(native.height * windowScale);
            switch (windowRequest)
            {
                case "borderless": Screen.SetResolution(width, height, FullScreenMode.FullScreenWindow); break;
                case "exclusive": Screen.SetResolution(width, height, FullScreenMode.ExclusiveFullScreen); break;
                case "maximized": Screen.SetResolution(width, height, FullScreenMode.MaximizedWindow); break;
                default: Screen.fullScreenMode = FullScreenMode.Windowed; break;
            }
        }

        // Per-frame pacing trace. FrameTimingManager reports a frame a few frames late, so each line pairs this
        // frame's delta time with the newest completed frame's timings; present_interval_ms is the time between
        // the present calls of consecutive completed frames (-1 when a frame was skipped in the report).
        void TraceFrame(float now, bool collected)
        {
            if (frameTracePath == null) return;
            double main = -1, wait = -1, render = -1, gpu = -1, interval = -1; uint sync = 0;
            if (FrameTimingManager.GetLatestTimings(1, traceTimings) > 0 && traceTimings[0].frameStartTimestamp != lastTracedFrame)
            {
                var timing = traceTimings[0];
                main = timing.cpuMainThreadFrameTime; wait = timing.cpuMainThreadPresentWaitTime;
                render = timing.cpuRenderThreadFrameTime; gpu = timing.gpuFrameTime; sync = timing.syncInterval;
                if (lastPresentCalled > 0 && timing.cpuTimePresentCalled > lastPresentCalled)
                    interval = (timing.cpuTimePresentCalled - lastPresentCalled) * 1000.0 / FrameTimingManager.GetCpuTimerFrequency();
                lastTracedFrame = timing.frameStartTimestamp; lastPresentCalled = timing.cpuTimePresentCalled;
            }
            frameTrace.AppendFormat(CultureInfo.InvariantCulture, "{0:F4},{1:F3},{2},{3},{4},{5:F2},{6:F2},{7:F2},{8:F2},{9:F3},{10}\n",
                now, Time.unscaledDeltaTime * 1000, sweepPhase, Application.isFocused ? 1 : 0, collected ? 1 : 0, main, wait, render, gpu, interval, sync);
            if (frameTrace.Length > 60000) FlushFrameTrace();
        }

        void FlushFrameTrace()
        {
            if (frameTracePath == null || frameTrace.Length == 0) return;
            File.AppendAllText(frameTracePath, frameTrace.ToString());
            frameTrace.Clear();
        }

        void ApplyFrameTarget()
        {
            ApplyWindowRequest();
            if (fpsTarget <= 0) return;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = fpsTarget;
        }

        // Runs at the start of every Update, before input is read, so the sweep turns the view every frame
        // exactly like a mouse would (the movement autopilot only changes yaw on 30 Hz input steps).
        void DriveSweep(float now, float dt)
        {
            sweepTrigger = false;
            if (!sweep || own == null || world == null) { sweepPhase = "play"; return; }
            if (own[6].Int <= 0 || state["winner"]["label"].Text != null) { sweepStarted = -1; sweepPhase = "dead"; return; }
            if (!captured && Application.isFocused) Capture(true);
            if (sweepStarted < 0) { sweepStarted = now; sweepYaw = yaw; sweepPitch = 2; }
            if (sweepFirst < 0) sweepFirst = now;
            float t = now - sweepStarted, local = Mathf.Repeat(t, 4);
            if (sweepVehicle) { DriveVehicleSweep(t, local); return; }
            int slot = (int)(Mathf.Repeat(t, 24) / 4);
            sweepPhase = slot switch { 0 => "still", 1 => "rotate", 2 => "strafe", 3 => "pitch", 4 => "track", _ => "run" };
            // Echo mode reaches its phase quickly, since every death restarts the sequence: 4 s still, 8 s echo.
            if (sweepEcho) sweepPhase = Mathf.Repeat(t, 12) < 4 ? "still" : "echo";
            // Sinusoids start and end each phase at the base pose, so phase changes add no extra turn.
            float wave = Mathf.Sin(local * Mathf.PI * 2 * .75f);
            if (sweepPhase == "echo") DriveEcho(now);
            switch (sweepPhase)
            {
                case "rotate": yaw = Mathf.Repeat(sweepYaw + 80 * wave, 360); pitch = sweepPitch; break;     // peak ~377 deg/s
                case "pitch": yaw = sweepYaw; pitch = sweepPitch + 32 * Mathf.Sin(local * Mathf.PI * 2 * .5f); break;
                case "track": yaw = Mathf.Repeat(sweepYaw + 30 * Mathf.Sin(local * Mathf.PI * 2 * .5f), 360); pitch = sweepPitch; sweepTrigger = true; break;
                case "strafe": yaw = sweepYaw; pitch = sweepPitch; sweepTrigger = true; break;
                case "run": break;
                default: yaw = sweepYaw; pitch = sweepPitch; break;
            }
        }

        // Combat Echo: a dodge leaves the echo; 0.4 s later fire from it, and on every other dodge swap to it
        // when the server has recall on. Same messages as the X and Z keys.
        void DriveEcho(float now)
        {
            if (echoDue < 0 || now < echoDue || now < echoAwaitUntil) return;
            if (activeEcho == 0 || now >= echoExpires || own[15].Int >= 0 || own[16].Int >= 0) { echoDue = -1; return; }
            bool swap = echoSwapNext && state["interactions"]["recall"].Bool;
            SendEcho(false, swap);
            if (swap) echoSwapped++; else echoFired++;
            echoSwapNext = !echoSwapNext;
            echoDue = -1;
        }

        // Vehicles: walk to the nearest free hull and press use, then drive three 4 s phases.
        void DriveVehicleSweep(float t, float local)
        {
            if (own[16].Int < 0)
            {
                sweepPhase = "board";
                float best = float.MaxValue;
                var items = state["vehicles"].Items;
                if (items != null)
                    foreach (var hull in items)
                    {
                        if (hull[5].Int <= 0 || hull[4].Text != null || Mathf.Abs(hull[12].Float) > 1.5f) continue;
                        var to = new Vector3(hull[7].Float - display.x, 0, hull[8].Float - display.z);
                        if (to.sqrMagnitude >= best) continue;
                        best = to.sqrMagnitude;
                        yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    }
                boardPress = best < float.MaxValue ? Mathf.Sqrt(best) : -1;
                pitch = 2;
                return;
            }
            int slot = (int)(Mathf.Repeat(t, 12) / 4);
            sweepPhase = slot switch { 0 => "drive", 1 => "drive-turn", _ => "drive-boost" };
            if (sweepPhase == "drive-turn") yaw = Mathf.Repeat(yaw + 40 * Mathf.Sin(local * Mathf.PI) * Time.unscaledDeltaTime, 360);
            pitch = 4;
        }

        // Movement for the sweep phases, through the same command bits as the keyboard.
        bool SweepInput(ref int bits, ref float horizontal, ref float vertical)
        {
            if (!sweep || sweepPhase == "play" || sweepPhase == "dead") return false;
            float t = Time.unscaledTime - sweepStarted;
            horizontal = vertical = 0;
            if (sweepPhase == "board")
            {
                // Walk straight at the hull; within boarding range stand still and press use twice a second.
                vertical = boardPress > 1.9f ? 1 : 0;
                if (boardPress >= 0 && boardPress <= 2.6f && Mathf.Repeat(t, .5f) < Motor.Tick) bits |= 1 << 9;
                if (boardPress > 6) bits |= 1 << 1;
                return true;
            }
            if (sweepPhase.StartsWith("drive"))
            {
                vertical = 1;
                horizontal = sweepPhase == "drive" ? Mathf.Sin(t * .9f) * .25f : sweepPhase == "drive-turn" ? Mathf.Sin(t * 1.6f) * .9f : Mathf.Sin(t * .7f) * .35f;
                if (sweepPhase == "drive-boost") bits |= 1 << 1;
                return true;
            }
            bool left = Mathf.Repeat(t, 1.2f) < .6f;
            if (sweepPhase == "strafe" || sweepPhase == "track") horizontal = left ? 1 : -1;
            if (sweepPhase != "run" && sweepPhase != "echo") return true;
            vertical = 1;
            horizontal = Mathf.Sin(t * 2.1f) * .8f;
            bits |= 1 << 1;
            if (Mathf.Repeat(t, 1.9f) < Motor.Tick) bits |= 1 << 5;
            if (Mathf.Repeat(t + .9f, 2.7f) < Motor.Tick)
            {
                bits |= 1 << 6;
                if (sweepPhase == "echo") echoDue = Time.unscaledTime + .4f;
            }
            return true;
        }

        PhaseStats Phase()
        {
            if (!phaseStats.TryGetValue(sweepPhase, out var stats)) phaseStats[sweepPhase] = stats = new PhaseStats();
            return stats;
        }

        // Called from the reticle painter on Repaint with the crosshair centre in GUI units.
        void NoteReticle(Vector2 drawn, float w, float h)
        {
            if (frameLogPath == null) return;
            float scale = Screen.height / h;
            var stats = Phase();
            stats.Frames++;
            stats.Offset.Add((drawn - new Vector2(w / 2, h / 2)).magnitude * scale);
            if (!float.IsNaN(lastReticle.x)) stats.Jump.Add((drawn - lastReticle).magnitude * scale);
            lastReticle = drawn;
            Vector3 eyeAhead = predicted.Position - display;
            stats.Lag.Add(new Vector2(eyeAhead.x, eyeAhead.z).magnitude * 100);
            float roll = Mathf.Abs(Mathf.DeltaAngle(0, view.transform.eulerAngles.z));
            stats.Roll = Mathf.Max(stats.Roll, roll);
            stats.FovMin = Mathf.Min(stats.FovMin, view.fieldOfView);
            stats.FovMax = Mathf.Max(stats.FovMax, view.fieldOfView);
            stats.ReticleRange += Vector3.Distance(view.transform.position, reticleWorld);
            // Camera smoothness on foot and in vehicles: frame-to-frame change of the camera's ground speed,
            // relative to that speed, while it moves faster than 2 m/s.
            Vector3 camera = view.transform.position;
            float dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
            float cameraSpeed = float.IsNaN(lastCamera.x) ? -1 : new Vector2(camera.x - lastCamera.x, camera.z - lastCamera.z).magnitude / dt;
            if (cameraSpeed > 2 && lastCameraSpeed > 2 && cameraSpeed < 60)
            {
                stats.CameraJudder += Mathf.Abs(cameraSpeed - lastCameraSpeed) / (.5f * (cameraSpeed + lastCameraSpeed));
                stats.CameraSpeed += cameraSpeed;
                stats.CameraSamples++;
            }
            lastCamera = camera; lastCameraSpeed = cameraSpeed;
            // The hull we drive, as the chase camera frames it: how far it moves in view space from one frame to the
            // next (0 when it rides rigidly with the camera), and how evenly it moves over the ground.
            if (own[16].Int >= 0 && own[6].Int > 0 && vehicles.TryGetValue(own[16].Int, out var driven))
            {
                Vector3 inView = view.transform.InverseTransformPoint(driven.Position);
                if (!float.IsNaN(lastHullInView.x)) stats.HullJump.Add((inView - lastHullInView).magnitude * 100);
                lastHullInView = inView;
                if (driven.ShownSpeed > 2 && driven.PreviousShownSpeed > 2 && driven.ShownSpeed < 60)
                {
                    stats.HullJudder += Mathf.Abs(driven.ShownSpeed - driven.PreviousShownSpeed) / (.5f * (driven.ShownSpeed + driven.PreviousShownSpeed));
                    stats.HullSamples++;
                }
            }
            else lastHullInView = new Vector3(float.NaN, 0, 0);
            if (burstIndex >= 0 && burstIndex < burstReticle.Length) burstReticle[burstIndex] = (drawn - new Vector2(w / 2, h / 2)) * scale;
        }

        void NoteViewCorrection(float metres)
        {
            if (frameLogPath == null || metres <= .001f || own[6].Int <= 0) return;
            viewCorrections++;
            viewCorrectionSum += metres;
            viewCorrectionMax = Mathf.Max(viewCorrectionMax, metres);
        }

        void FlushViewDiagnostics()
        {
            if (frameLogPath == null) return;
            static float P(List<float> list, float q)
            {
                if (list.Count == 0) return 0;
                list.Sort();
                return list[Mathf.Min(list.Count - 1, (int)(q * list.Count))];
            }
            foreach (var pair in phaseStats)
            {
                var s = pair.Value;
                if (s.Frames < 10) continue;
                float mean = 0; foreach (var v in s.Offset) mean += v; mean /= s.Offset.Count;
                File.AppendAllText(frameLogPath, string.Format(CultureInfo.InvariantCulture,
                    "  view {0} frames={1} reticle_off_px mean={2:F1} p95={3:F1} max={4:F1} reticle_jump_px p50={5:F1} p95={6:F1} max={7:F1} eye_ahead_cm p50={8:F1} p95={9:F1} roll_max={10:F2} fov={11:F1}-{12:F1} aim_m={13:F1} cam_judder={14:F1}% cam_speed={15:F1} cam_samples={16} hull_jump_cm p50={17:F1} p95={18:F1} max={19:F1} hull_judder={20:F1}% hull_samples={21}\n",
                    pair.Key, s.Frames, mean, P(s.Offset, .95f), P(s.Offset, 1), P(s.Jump, .5f), P(s.Jump, .95f), P(s.Jump, 1),
                    P(s.Lag, .5f), P(s.Lag, .95f), s.Roll, s.FovMin, s.FovMax, s.ReticleRange / s.Frames,
                    s.CameraSamples > 0 ? s.CameraJudder / s.CameraSamples * 100 : -1, s.CameraSpeed / Mathf.Max(1, s.CameraSamples), s.CameraSamples,
                    P(s.HullJump, .5f), P(s.HullJump, .95f), P(s.HullJump, 1), s.HullSamples > 0 ? s.HullJudder / s.HullSamples * 100 : -1, s.HullSamples));
            }
            phaseStats.Clear();
            lastReticle = new Vector2(float.NaN, float.NaN);
            lastCamera = new Vector3(float.NaN, 0, 0);
            lastHullInView = new Vector3(float.NaN, 0, 0);
            if (sweepEcho || sweepVehicle)
                File.AppendAllText(frameLogPath, string.Format(CultureInfo.InvariantCulture, "  sweep echo_fired={0} echo_swapped={1} driving={2}\n",
                    echoFired, echoSwapped, own != null && own[16].Int >= 0 ? 1 : 0));
            echoFired = echoSwapped = 0;
            File.AppendAllText(frameLogPath, string.Format(CultureInfo.InvariantCulture,
                "  corrections count={0} mean_cm={1:F1} max_cm={2:F1} clean_view={3} fps_target={4} vsync={5} msaa={6} quality={7}\n",
                viewCorrections, viewCorrections > 0 ? viewCorrectionSum / viewCorrections * 100 : 0, viewCorrectionMax * 100, cleanView ? 1 : 0,
                fpsTarget, QualitySettings.vSyncCount, QualitySettings.antiAliasing, QualitySettings.names[QualitySettings.GetQualityLevel()]));
            viewCorrections = 0; viewCorrectionSum = viewCorrectionMax = 0;
            var monitor = Screen.currentResolution;
            File.AppendAllText(frameLogPath, string.Format(CultureInfo.InvariantCulture,
                "  display mode={0} window={1}x{2} display={3}x{4} refresh_hz={5:F2} requested={6}\n",
                Screen.fullScreenMode, Screen.width, Screen.height, monitor.width, monitor.height, monitor.refreshRateRatio.value, windowRequest ?? "-"));
            FlushFrameTrace();
        }

        void UpdateBurst(float now)
        {
            if (burstPath == null || !sweep || burstIndex >= 0) return;
            if (sweepPhase != "rotate" && sweepPhase != "strafe" && sweepPhase != "track" && sweepPhase != "run"
                && sweepPhase != "drive" && sweepPhase != "drive-turn" && sweepPhase != "drive-boost") return;
            if (burstTaken.Contains(sweepPhase) || now - sweepFirst < 20) return;
            float local = Mathf.Repeat(now - sweepStarted, 4);
            if (local < 1.6f || local > 2.4f) return;
            burstTaken.Add(sweepPhase);
            burstName = sweepPhase;
            StartCoroutine(Burst(burstPath, 1));
        }

        System.Collections.IEnumerator Burst(string folder, int stride)
        {
            int width = Mathf.Min(Screen.width, 960), height = Mathf.Min(Screen.height, 540);
            if (burstFrames == null)
            {
                burstFrames = new Texture2D[8];
                for (int i = 0; i < burstFrames.Length; i++) burstFrames[i] = new Texture2D(width, height, TextureFormat.RGB24, false);
            }
            var region = new Rect((Screen.width - width) / 2, (Screen.height - height) / 2, width, height);
            for (burstIndex = 0; burstIndex < burstFrames.Length; burstIndex++)
            {
                for (int wait = 0; wait < stride; wait++) yield return new WaitForEndOfFrame();
                burstFrames[burstIndex].ReadPixels(region, 0, 0, false);
                burstDt[burstIndex] = Time.unscaledDeltaTime * 1000;
            }
            burstIndex = -1;
            var notes = new List<string>();
            for (int i = 0; i < burstFrames.Length; i++)
            {
                burstFrames[i].Apply(false);
                File.WriteAllBytes(Path.Combine(folder, $"{world.Spec.id}-{burstName}-{i}.png"), burstFrames[i].EncodeToPNG());
                notes.Add(string.Format(CultureInfo.InvariantCulture, "{0} dt_ms={1:F1} reticle_dx={2:F1} reticle_dy={3:F1}", i, burstDt[i], burstReticle[i].x, burstReticle[i].y));
            }
            File.WriteAllLines(Path.Combine(folder, $"{world.Spec.id}-{burstName}.txt"), notes);
        }
    }
}
