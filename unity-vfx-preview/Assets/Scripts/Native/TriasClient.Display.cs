using System.Globalization;
using System.IO;
using UnityEngine;

namespace Trias.Native
{
    // Window mode and resolution, in the pause menu and the lobby settings.
    // Celá obrazovka is borderless fullscreen (FullScreenWindow): on a MacBook Air M2 it missed 0.09-0.20 % of 60 Hz
    // refreshes at native size against 0.69 % in a window (ART-DIRECTION, waves 17 and 19). Native size leaves thin
    // GPU headroom (p99 17.3-17.5 ms), so the lower steps render fewer pixels and the system scales the image up.
    // A window is sized to the same fraction of the display, at most 90 % so its title bar fits.
    // Unity keeps the chosen mode and size in its own player preferences, so the choice survives a restart.
    public sealed partial class TriasClient
    {
        static readonly float[] DisplayScales = { 1f, .83f, .67f, .5f };
        bool displayFullscreen;
        int displayStep = -1;
        float displayAppliedAt = -10;

        // Re-read what the screen is doing unless we changed it a moment ago (the change lands a frame or two later),
        // so the panel also follows a switch made with the window's own controls.
        void ReadDisplay()
        {
            if (displayStep >= 0 && Time.unscaledTime - displayAppliedAt < 1) return;
            var info = Screen.mainWindowDisplayInfo;
            displayFullscreen = Screen.fullScreenMode != FullScreenMode.Windowed;
            float scale = info.width > 0 ? (float)Screen.width / info.width / (displayFullscreen ? 1 : .9f) : 1;
            int best = 0;
            for (int i = 1; i < DisplayScales.Length; i++)
                if (Mathf.Abs(DisplayScales[i] - scale) < Mathf.Abs(DisplayScales[best] - scale)) best = i;
            displayStep = best;
        }

        void ApplyDisplay(bool fullscreen, int step)
        {
            displayFullscreen = fullscreen;
            displayStep = Mathf.Clamp(step, 0, DisplayScales.Length - 1);
            displayAppliedAt = Time.unscaledTime;
            var (width, height) = DisplaySize(fullscreen, displayStep);
            Screen.SetResolution(width, height, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        static (int, int) DisplaySize(bool fullscreen, int step)
        {
            var info = Screen.mainWindowDisplayInfo;
            float scale = DisplayScales[step] * (fullscreen ? 1 : .9f);
            int width = Mathf.Max(640, Mathf.RoundToInt(info.width * scale / 2) * 2);
            int height = Mathf.Max(360, Mathf.RoundToInt(info.height * scale / 2) * 2);
            return (width, height);
        }

        string DisplayLabel()
        {
            var (width, height) = DisplaySize(displayFullscreen, displayStep);
            return width + " × " + height;
        }

        // Two rows. In the pause menu they follow the other options (label left, controls in the 219 px column);
        // in the lobby they stand in the free right-hand column, labels above the controls.
        void DisplayOptions(Rect row, bool stacked = false)
        {
            ReadDisplay();
            const string modeKey = "display.mode", sizeKey = "display.size";
            float cx = stacked ? row.x : row.x + 156, labelDy = stacked ? -24 : 1, labelX = row.x;
            Rect modeRow = row, sizeRow = new Rect(row.x, row.y + (stacked ? 62 : 30), row.width, row.height);
            hudText.Draw(new Rect(labelX, modeRow.y + labelDy, 145, 24), "Zobrazení", stacked ? caption : section);
            bool fullscreen = displayFullscreen;
            float split = stacked ? 92 : 66;
            if (Preset(new Rect(cx, modeRow.y + 3, split, 26), "Okno", null, !fullscreen)) fullscreen = false;
            if (Preset(new Rect(cx + split + 5, modeRow.y + 3, stacked ? 92 : 148, 26), stacked ? "Celá obr." : "Celá obrazovka", null, fullscreen)) fullscreen = true;
            int step = displayStep;
            hudText.Draw(new Rect(labelX, sizeRow.y + labelDy, 160, 24), stacked ? "Rozlišení  " + Mathf.RoundToInt(DisplayScales[displayStep] * 100) + "%" : "Rozlišení", stacked ? caption : section);
            if (Preset(new Rect(cx, sizeRow.y + 3, 28, 26), "<", null, false)) step++;
            hudText.Draw(new Rect(cx + 36, sizeRow.y + 2, 128, 26), DisplayLabel(), caption);
            if (Preset(new Rect(cx + (stacked ? 161 : 191), sizeRow.y + 3, 28, 26), ">", null, false)) step--;
            if (!stacked) hudText.Draw(new Rect(row.x + 385, sizeRow.y + 2, 54, 26), Mathf.RoundToInt(DisplayScales[displayStep] * 100) + "%", caption);
            if (world == null)
            {
                // Lobby keyboard navigation, as for the other options: left and right change the focused row.
                var evt = Event.current;
                if (evt.type == EventType.Layout) { lobbyControls.Add(modeKey); lobbyControls.Add(sizeKey); }
                if (lobbyFocus == modeKey || lobbyFocus == sizeKey)
                {
                    Fill(new Rect(cx - 4, (lobbyFocus == modeKey ? modeRow.y : sizeRow.y) + 31, stacked ? 197 : 227, 1), Chalk);
                    if (evt.type == EventType.KeyDown && (evt.keyCode == KeyCode.LeftArrow || evt.keyCode == KeyCode.RightArrow))
                    {
                        bool right = evt.keyCode == KeyCode.RightArrow;
                        if (lobbyFocus == modeKey) fullscreen = right;
                        else step += right ? -1 : 1;
                        evt.Use();
                    }
                }
            }
            step = Mathf.Clamp(step, 0, DisplayScales.Length - 1);
            if (fullscreen != displayFullscreen || step != displayStep) ApplyDisplay(fullscreen, step);
        }

        // -trias-display-cycle <dir>: in the lobby settings (or, with -trias-invite, in the match's pause menu), applies every mode and resolution step in turn, logs what the
        // screen reports 1.5 s later (display.log) and saves the settings page for each, then quits. Development check.
        // -trias-display-view: in the match, without the pause menu; each step holds 3 s and appends its case to display.ready
        // after 1.5 s, so an outside `screencapture` can record what the display actually shows (the system's upscale).
        string displayCyclePath;
        bool displayCycleMatch, displayCycleView, displayCycleReady;
        int displayCycleIndex = -1;
        float displayCycleAt;

        void InitDisplayCycle(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-trias-display-cycle") displayCyclePath = args[i + 1];
            if (displayCyclePath == null) return;
            // With an invite the cycle runs in the match's pause menu instead of the lobby.
            displayCycleMatch = System.Array.IndexOf(args, "-trias-invite") >= 0;
            displayCycleView = displayCycleMatch && System.Array.IndexOf(args, "-trias-display-view") >= 0;
            Directory.CreateDirectory(displayCyclePath);
            File.WriteAllText(Path.Combine(displayCyclePath, "display.log"), "case,fullscreen,step,requested,mode,screen,display\n");
        }

        void UpdateDisplayCycle(float now)
        {
            if (displayCyclePath == null || Time.frameCount < 60) return;
            if (displayCycleMatch)
            {
                if (world == null || own == null || own[6].Int <= 0) return;
                if (captured && !displayCycleView) Capture(false);
            }
            else if (world != null) return;
            else lobbyPage = LobbyPage.Settings;
            if (displayCycleView && displayCycleIndex >= 0 && !displayCycleReady && now >= displayCycleAt - 1.5f)
            {
                displayCycleReady = true;
                File.AppendAllText(Path.Combine(displayCyclePath, "display.ready"), displayCycleIndex + "\n");
            }
            if (displayCycleIndex >= 0 && now < displayCycleAt) return;
            if (displayCycleIndex >= 0)
            {
                bool fullscreen = displayCycleIndex / DisplayScales.Length == 1;
                int step = displayCycleIndex % DisplayScales.Length;
                var (width, height) = DisplaySize(fullscreen, step);
                var info = Screen.mainWindowDisplayInfo;
                File.AppendAllText(Path.Combine(displayCyclePath, "display.log"), string.Format(CultureInfo.InvariantCulture,
                    "{0},{1},{2},{3}x{4},{5},{6}x{7},{8}x{9}\n", displayCycleIndex, fullscreen ? 1 : 0, step, width, height,
                    Screen.fullScreenMode, Screen.width, Screen.height, info.width, info.height));
                StartCoroutine(CaptureFrame(Path.Combine(displayCyclePath, $"{(displayCycleView ? "view" : displayCycleMatch ? "pause" : "settings")}-{(fullscreen ? "full" : "window")}-{step}.png")));
            }
            displayCycleIndex++;
            if (displayCycleIndex >= DisplayScales.Length * 2) { displayCyclePath = null; Application.Quit(); return; }
            ApplyDisplay(displayCycleIndex / DisplayScales.Length == 1, displayCycleIndex % DisplayScales.Length);
            displayCycleAt = now + (displayCycleView ? 3f : 1.5f);
            displayCycleReady = false;
        }
    }
}
