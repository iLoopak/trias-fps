using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Profiling;

namespace Trias.Native
{
    // Copy to Assets/Scripts in a scratch build. Captures the actual backbuffer including IMGUI.
    public sealed class DepartureReviewProbe : MonoBehaviour
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        string folder;
        TriasClient client;
        FieldInfo Page => typeof(TriasClient).GetField("lobbyPage",Private);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Activate()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TRIAS_DEPARTURE_REVIEW")))
                new GameObject("Departure review").AddComponent<DepartureReviewProbe>();
        }

        IEnumerator Start()
        {
            folder = Environment.GetEnvironmentVariable("TRIAS_DEPARTURE_REVIEW");
            Directory.CreateDirectory(folder);
            client = FindFirstObjectByType<TriasClient>();
            if (client == null) yield break;
            Application.runInBackground = true;
            foreach (string page in Enum.GetNames(Page.FieldType))
            {
                Page.SetValue(client,Enum.Parse(Page.FieldType,page));
                yield return new WaitForSecondsRealtime(.5f);
                yield return new WaitForEndOfFrame();
                var shot = new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
                shot.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);
                shot.Apply();
                File.WriteAllBytes(Path.Combine(folder,page+".png"),shot.EncodeToPNG());
                if (page == "Home")
                {
                    // Crop the header while retaining the subject, primary actions and footer.
                    float scale = Mathf.Min(shot.width/1280f,shot.height/720f);
                    int top = Mathf.CeilToInt((shot.height-690*scale)*.5f+92*scale);
                    var crop = new Texture2D(shot.width,shot.height-top,TextureFormat.RGB24,false);
                    crop.SetPixels(shot.GetPixels(0,0,crop.width,crop.height));
                    crop.Apply();
                    File.WriteAllBytes(Path.Combine(folder,"Home-without-header.png"),crop.EncodeToPNG());
                    Destroy(crop);
                }
                Destroy(shot);
                // Exclude PNG encoding, startup, and transition frames from steady-state samples.
                for (int i=0;i<15;i++) yield return null;
                var ms = new float[180];
                var timing = new FrameTiming[1];
                double cpu = 0, gpu = 0;
                int cpuCount = 0, gpuCount = 0;
                ulong previousFrame = 0;
                for (int i=0;i<ms.Length;i++)
                {
                    yield return null;
                    ms[i] = Time.unscaledDeltaTime*1000;
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1,timing) == 0 || timing[0].frameStartTimestamp == previousFrame) continue;
                    previousFrame = timing[0].frameStartTimestamp;
                    if (timing[0].cpuFrameTime > 0) { cpu += timing[0].cpuFrameTime; cpuCount++; }
                    if (timing[0].gpuFrameTime > 0) { gpu += timing[0].gpuFrameTime; gpuCount++; }
                }
                Array.Sort(ms);
                if (cpuCount > 0) Debug.Log($"DEPARTURE {page} CPU mean {cpu/cpuCount:F2} ms ({cpuCount} samples)");
                if (gpuCount > 0) Debug.Log($"DEPARTURE {page} GPU mean {gpu/gpuCount:F2} ms ({gpuCount} samples)");
                Debug.Log(FormattableString.Invariant($"DEPARTURE {page} {Screen.width}x{Screen.height} {Screen.fullScreenMode} frame_ms p50={ms[89]:F2} p95={ms[170]:F2} p99={ms[178]:F2} total_allocated_bytes={Profiler.GetTotalAllocatedMemoryLong()}"));
            }
            Application.Quit();
        }
    }
}
