using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Saga.Rendering.Editor
{
    // reads linear radiance off every grid sphere from face-on to the rim, so the furnace result becomes numbers to chart instead of a picture to eyeball
    public static class SagaFurnaceMeasure
    {
        // in the project: an installed package is read-only
        const string OutputFolder = "Assets/Saga/Captures";
        // Tools~ is skipped by the asset importer, so the script lives in the package without Unity treating it as an asset
        const string ChartScriptPath = "Packages/com.saltbox.saga/Rendering/Debug/Furnace/Testing/furnace_chart.py";
        // 4K so the N·V 0.2 sample lands about 3 pixels inside the silhouette; at 1080p it's under 2 and can pick up background
        const int RenderWidth = 3840;
        const int RenderHeight = 2160;
        // the same view angles on every sphere, so a column in the overview compares like with like; stops at 0.2 because nearer the rim the pixel straddles the silhouette
        static readonly float[] TargetNdotV = { 1.0f, 0.9f, 0.8f, 0.7f, 0.6f, 0.5f, 0.4f, 0.3f, 0.2f };

        public static void Measure(Camera gridCamera, Transform sphereGrid, string environmentLabel)
        {
            if (gridCamera == null || sphereGrid == null)
            {
                Debug.LogError("[SagaFurnace] Measuring needs the grid camera and sphere grid. Run Saga > Rebuild Furnace Scene.");
                return;
            }

            // float and linear: an energy-balance-off rim reads above 1, which an 8-bit target would clip to exactly the value being tested for
            var target = new RenderTexture(RenderWidth, RenderHeight, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            target.Create();
            Texture2D readback = null;

            try
            {
                Render(gridCamera, target);
                readback = Readback(target);
                string csv = BuildCsv(gridCamera, sphereGrid, readback);
                WriteCsv(csv, environmentLabel);
                GenerateCharts();
            }
            finally
            {
                if (readback != null) Object.DestroyImmediate(readback);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }

        // the render request draws into the target without touching the camera's own targetTexture, so the Game view is left as it was
        static void Render(Camera gridCamera, RenderTexture target)
        {
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(gridCamera, request))
            {
                RenderPipeline.SubmitRenderRequest(gridCamera, request);
                return;
            }

            RenderTexture previousTarget = gridCamera.targetTexture;
            gridCamera.targetTexture = target;
            gridCamera.Render();
            gridCamera.targetTexture = previousTarget;
        }

        static Texture2D Readback(RenderTexture target)
        {
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = target;
            var readback = new Texture2D(RenderWidth, RenderHeight, TextureFormat.RGBAFloat, false, true);
            readback.ReadPixels(new Rect(0, 0, RenderWidth, RenderHeight), 0, 0);
            readback.Apply(false);
            RenderTexture.active = previousActive;
            return readback;
        }

        static string BuildCsv(Camera gridCamera, Transform sphereGrid, Texture2D readback)
        {
            var csv = new StringBuilder("sphere,metallic,roughness,multiscatter,energyBalance,NdotV,red,green,blue,luminance\n");
            Vector3 cameraPosition = gridCamera.transform.position;

            foreach (Renderer sphere in sphereGrid.GetComponentsInChildren<Renderer>(true))
            {
                Material material = sphere.sharedMaterial;
                if (material == null) continue;

                float metallic = material.GetFloat("_Metallic");
                float roughness = material.GetFloat("_Roughness");
                // recorded per row so a CSV still says which fixes were on after the materials have been toggled back
                bool multiscatter = !material.IsKeywordEnabled("_MULTISCATTER_OFF");
                bool energyBalance = !material.IsKeywordEnabled("_ENERGY_BALANCE_OFF");

                Vector3 centre = sphere.bounds.center;
                float radius = sphere.bounds.extents.x;
                float cameraDistance = Vector3.Distance(cameraPosition, centre);
                Vector3 towardCamera = (cameraPosition - centre).normalized;
                // the furnace lights every direction alike, so any walk direction works; the camera's up keeps it on screen and off the neighbours to either side
                Vector3 up = gridCamera.transform.up;
                Vector3 walkDirection = (up - Vector3.Dot(up, towardCamera) * towardCamera).normalized;

                foreach (float targetNdotV in TargetNdotV)
                {
                    float cosine = NormalAngleCosine(targetNdotV, radius, cameraDistance);
                    Vector3 normal = cosine * towardCamera + Mathf.Sqrt(Mathf.Max(0f, 1f - cosine * cosine)) * walkDirection;
                    Vector3 surfacePoint = centre + radius * normal;
                    // recomputed rather than trusting the target, so the CSV records what the pixel actually saw
                    float NdotV = Vector3.Dot(normal, (cameraPosition - surfacePoint).normalized);

                    // viewport rather than screen coordinates, so the lookup follows the render target's size and not the Game view's; both origins are bottom-left
                    Vector3 viewport = gridCamera.WorldToViewportPoint(surfacePoint);
                    int pixelX = Mathf.Clamp((int)(viewport.x * RenderWidth), 0, RenderWidth - 1);
                    int pixelY = Mathf.Clamp((int)(viewport.y * RenderHeight), 0, RenderHeight - 1);
                    Color radiance = readback.GetPixel(pixelX, pixelY);
                    // Rec. 709 weights, the same primaries the linear render target is in
                    float luminance = 0.2126f * radiance.r + 0.7152f * radiance.g + 0.0722f * radiance.b;

                    csv.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0},{1:F2},{2:F2},{3},{4},{5:F4},{6:F5},{7:F5},{8:F5},{9:F5}",
                        sphere.name, metallic, roughness, multiscatter ? 1 : 0, energyBalance ? 1 : 0, NdotV,
                        radiance.r, radiance.g, radiance.b, luminance));
                }
            }

            return csv.ToString();
        }

        // cos of the normal's angle from the centre-to-camera axis giving this N·V: t = (d cos - r) / |d axis - r N|, squared and solved; V leans off the axis for a near camera, so N·V = 0 is at cos = r / d
        static float NormalAngleCosine(float targetNdotV, float radius, float cameraDistance)
        {
            float sinSq = 1f - targetNdotV * targetNdotV;
            float root = Mathf.Sqrt(Mathf.Max(0f, cameraDistance * cameraDistance - radius * radius * sinSq));
            return Mathf.Clamp01((radius * sinSq + targetNdotV * root) / cameraDistance);
        }

        static void WriteCsv(string csv, string environmentLabel)
        {
            string fileName = $"FurnaceMeasure_{environmentLabel}_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
            string assetPath = $"{OutputFolder}/{fileName}";
            string fullPath = Path.GetFullPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllText(fullPath, csv);
            AssetDatabase.ImportAsset(assetPath);

            Debug.Log($"[SagaFurnace] Wrote {assetPath}");
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath));
        }

        // runs without arguments, so the script reads every measurement in Captures and each toggle state stays on the chart as its own line
        static void GenerateCharts()
        {
            string scriptPath = Path.GetFullPath(ChartScriptPath);
            if (!File.Exists(scriptPath))
            {
                Debug.LogError($"[SagaFurnace] Chart script not found at {scriptPath}");
                return;
            }

            // the py launcher is what the python.org Windows installer puts on PATH; elsewhere python3 is the usual name
            string interpreter = Application.platform == RuntimePlatform.WindowsEditor ? "py" : "python3";
            var startInfo = new ProcessStartInfo(interpreter, $"\"{scriptPath}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            Process process;
            try
            {
                process = Process.Start(startInfo);
            }
            catch (Win32Exception)
            {
                Debug.LogError($"[SagaFurnace] Couldn't start '{interpreter}'. Install Python with matplotlib, or run {ChartScriptPath} by hand.");
                return;
            }

            // read as it arrives, so a full pipe buffer can't stall the script mid-run
            var output = new StringBuilder();
            var errors = new StringBuilder();
            process.OutputDataReceived += (_, line) => { if (line.Data != null) lock (output) output.AppendLine(line.Data); };
            process.ErrorDataReceived += (_, line) => { if (line.Data != null) lock (errors) errors.AppendLine(line.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            // polled from the editor loop rather than waited on, so matplotlib's start-up doesn't freeze the editor; the AssetDatabase calls also need the main thread
            EditorApplication.CallbackFunction poll = null;
            poll = () =>
            {
                if (!process.HasExited) return;
                EditorApplication.update -= poll;
                // the parameterless wait also drains the async readers, so the last lines aren't lost
                process.WaitForExit();

                if (process.ExitCode == 0)
                {
                    Debug.Log($"[SagaFurnace] Charts updated\n{output}");
                    AssetDatabase.Refresh();
                }
                else
                {
                    Debug.LogError($"[SagaFurnace] Chart script failed (exit {process.ExitCode})\n{errors}");
                }
                process.Dispose();
            };
            EditorApplication.update += poll;
        }
    }
}
