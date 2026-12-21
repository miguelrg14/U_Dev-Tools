// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevTools.CaptureTools
{
    /// <summary>
    ///     Records a seamless looping GIF of a small turntable scene: the animation runs on a frame-locked clock while
    ///     recording, a second camera renders each frame at twice the size, the GPU hands the pixels back without
    ///     stalling, and the project's own encoder writes the file. The file is then read back and played in the panel
    /// </summary>
    [DemoScene("CT_CaptureTools")]
    public class CaptureToolsDemo : MonoBehaviour
    {
        static readonly (int w, int h)[] Sizes = { (320, 200), (400, 250), (560, 350) };
        static readonly int[] Rates = { 10, 20, 25 };
        static readonly int[] PaletteSizes = { 16, 64, 256 };
        const float Period = 4f;

        int sizeIndex = 1, rateIndex = 1, paletteIndex = 2;
        bool dither = true, supersample = true, followPath = true;

        OrbitCamera orbit;
        Camera captureCamera;
        RenderTexture target;
        readonly OrbitPath path = new OrbitPath { Period = Period };
        readonly List<(Transform t, Ease.Kind kind, Vector3 home)> movers = new List<(Transform, Ease.Kind, Vector3)>();
        Transform sculpture;
        float clock;

        // Recording state
        enum State { Live, Recording, Encoding, Done }
        State state;
        int frameCount, nextFrame, received;
        Color32[][] frames;
        int width, height, factor;
        float progress;
        CancellationTokenSource cancel;
        Task<Result> encoding;
        Result result;
        Texture2D[] preview;
        Texture2D paletteTexture;
        float previewClock;

        class Result
        {
            public byte[] Bytes;
            public GifFile Gif;
            public double Milliseconds, MeanError;
            public string Path;
            public string Error;
        }

        static readonly Color[] Palette =
        {
            new Color(0.95f, 0.45f, 0.3f), new Color(0.98f, 0.78f, 0.3f), new Color(0.45f, 0.82f, 0.45f),
            new Color(0.3f, 0.7f, 0.95f), new Color(0.65f, 0.5f, 0.95f), new Color(0.95f, 0.5f, 0.75f)
        };

        void Awake()
        {
            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(24, 26, 36, 255);
            if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
            orbit.Target = new Vector3(0f, 1f, 0f);

            path.Keys.Add(new OrbitKey(-30f, 22f, 8.5f));
            path.Keys.Add(new OrbitKey(60f, 12f, 7f));
            path.Keys.Add(new OrbitKey(150f, 30f, 9f));
            path.Keys.Add(new OrbitKey(240f, 16f, 7.5f));

            var shader = Resources.Load<Shader>("DevTools-CaptureLit");
            Material Mat(Color c, float checker = 0f)
            {
                var m = new Material(shader) { hideFlags = HideFlags.DontSave };
                m.SetColor("_Color", c);
                m.SetFloat("_Checker", checker);
                return m;
            }
            // Named here so that a web build does not strip it: primitives ask for it before the line below removes it
            _ = typeof(CapsuleCollider);
            GameObject Make(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
            {
                var g = GameObject.CreatePrimitive(type);
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(parent, false);
                g.transform.localPosition = position;
                g.transform.localScale = scale;
                g.GetComponent<MeshRenderer>().sharedMaterial = material;
                return g;
            }

            var root = new GameObject("Turntable").transform;
            Make(PrimitiveType.Cylinder, root, new Vector3(0f, -0.1f, 0f), new Vector3(9f, 0.1f, 9f), Mat(new Color(0.5f, 0.52f, 0.58f), 0.18f));
            sculpture = new GameObject("Sculpture").transform;
            sculpture.SetParent(root, false);
            Make(PrimitiveType.Cylinder, sculpture, new Vector3(0f, 0.3f, 0f), new Vector3(1.6f, 0.3f, 1.6f), Mat(new Color(0.85f, 0.85f, 0.88f)));
            Make(PrimitiveType.Cube, sculpture, new Vector3(0f, 1.25f, 0f), new Vector3(1f, 1f, 1f), Mat(new Color(0.95f, 0.45f, 0.3f))).transform.localRotation = Quaternion.Euler(35f, 45f, 0f);
            Make(PrimitiveType.Sphere, sculpture, new Vector3(0f, 2.3f, 0f), Vector3.one * 0.8f, Mat(new Color(0.3f, 0.7f, 0.95f)));

            // A ring of blocks, each bobbing with a different ease over one loop
            for (int i = 0; i < Ease.All.Length; i++)
            {
                float a = i * Mathf.PI * 2f / Ease.All.Length;
                var home = new Vector3(Mathf.Cos(a) * 3f, 0.35f, Mathf.Sin(a) * 3f);
                var block = Make(PrimitiveType.Cube, root, home, Vector3.one * 0.6f, Mat(Palette[i]));
                movers.Add((block.transform, Ease.All[i], home));
            }

            captureCamera = new GameObject("Capture camera").AddComponent<Camera>();
            captureCamera.transform.SetParent(cam.transform, false);
            captureCamera.CopyFrom(cam);
            captureCamera.enabled = false;
            RenderPipelineManager.endCameraRendering += OnEndCamera;

            if (Environment.GetCommandLineArgs() is { } args && Array.IndexOf(args, "-ctRecord") >= 0) StartRecording();
        }

        void OnDestroy()
        {
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
            cancel?.Cancel();
            if (target != null) target.Release();
            if (preview != null)
                foreach (var t in preview) Destroy(t);
        }

        void Animate(float time)
        {
            float phase = time / Period;
            sculpture.localRotation = Quaternion.Euler(0f, phase * 360f, 0f);
            foreach (var (t, kind, home) in movers)
            {
                t.localPosition = home + Vector3.up * (1.6f * Ease.PingPong(kind, phase));
                t.localRotation = Quaternion.Euler(0f, -phase * 360f, 0f);
            }
            if (followPath)
            {
                var key = path.Evaluate(time);
                orbit.Yaw = key.Yaw;
                orbit.Pitch = key.Pitch;
                orbit.Distance = key.Distance;
            }
        }

        void StartRecording()
        {
            (width, height) = Sizes[sizeIndex];
            factor = supersample ? 2 : 1;
            if (target != null) target.Release();
            target = new RenderTexture(width * factor, height * factor, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            captureCamera.targetTexture = target;
            frameCount = Mathf.RoundToInt(Period * Rates[rateIndex]);
            frames = new Color32[frameCount][];
            nextFrame = received = 0;
            followPath = true;
            state = State.Recording;
        }

        void Update()
        {
            if (state == State.Recording)
            {
                if (nextFrame < frameCount)
                {
                    // Frame-locked: however long a frame takes to render, the animation moves exactly 1/rate
                    clock = nextFrame * Period / frameCount;
                    captureCamera.enabled = true;
                    nextFrame++;
                }
                else captureCamera.enabled = false;

                if (received == frameCount) StartEncoding();
            }
            else clock += Time.deltaTime;

            Animate(clock);

            if (state == State.Encoding && encoding.IsCompleted)
            {
                result = encoding.IsFaulted ? new Result { Error = encoding.Exception?.GetBaseException().Message } : encoding.Result;
                if (result != null && result.Gif != null) BuildPreview(result.Gif);
                state = State.Done;
            }
            previewClock += Time.deltaTime;
        }

        void LateUpdate()
        {
            captureCamera.fieldOfView = Camera.main.fieldOfView;
        }

        void OnEndCamera(ScriptableRenderContext context, Camera cam)
        {
            if (cam != captureCamera || state != State.Recording || nextFrame == 0) return;
            int index = nextFrame - 1;
            if (frames[index] != null) return;
            int w = target.width, h = target.height, f = factor;
            AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, request =>
            {
                if (request.hasError || frames == null || index >= frames.Length) return;
                frames[index] = Downsample.BoxFlip(request.GetData<Color32>().ToArray(), w, h, f);
                received++;
            });
            // One frame on its way is enough: stop rendering until the next Update moves the clock
            captureCamera.enabled = false;
        }

        void StartEncoding()
        {
            state = State.Encoding;
            progress = 0f;
            cancel = new CancellationTokenSource();
            var token = cancel.Token;
            var options = new GifOptions
            {
                Colours = PaletteSizes[paletteIndex],
                Dither = dither,
                DelayCentiseconds = Mathf.RoundToInt(100f / Rates[rateIndex])
            };
            var captured = frames;
            int w = width, h = height;
            string folder = Path.Combine(Application.persistentDataPath, "Captures");
            string file = Path.Combine(folder, $"turntable_{DateTime.Now:yyyyMMdd_HHmmss}.gif");
            encoding = Threads.Run(() =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var bytes = GifWriter.Encode(captured, w, h, options, p => progress = p, () => token.IsCancellationRequested);
                if (bytes == null) return null;
                double ms = watch.Elapsed.TotalMilliseconds;
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(file, bytes);
                var gif = GifReader.Read(bytes);
                double error = 0;
                for (int f = 0; f < captured.Length; f++)
                for (int i = 0; i < captured[f].Length; i += 7)
                {
                    Color32 a = captured[f][i], b = gif.Frames[f][i];
                    error += Math.Sqrt((a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b));
                }
                error /= captured.Length * ((captured[0].Length + 6) / 7);
                return new Result { Bytes = bytes, Gif = gif, Milliseconds = ms, MeanError = error, Path = file };
            });
        }

        void BuildPreview(GifFile gif)
        {
            if (preview != null)
                foreach (var t in preview) Destroy(t);
            preview = new Texture2D[gif.Frames.Count];
            var flipped = new Color32[gif.Width * gif.Height];
            for (int f = 0; f < preview.Length; f++)
            {
                // Textures start at the bottom row
                for (int y = 0; y < gif.Height; y++)
                    Array.Copy(gif.Frames[f], y * gif.Width, flipped, (gif.Height - 1 - y) * gif.Width, gif.Width);
                var t = new Texture2D(gif.Width, gif.Height, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                t.SetPixels32(flipped);
                t.Apply(false, true);
                preview[f] = t;
            }
            int entries = gif.Palette.Length;
            int columns = Mathf.Min(32, entries), rows = Mathf.CeilToInt(entries / (float)columns);
            if (paletteTexture != null) Destroy(paletteTexture);
            paletteTexture = new Texture2D(columns, rows, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point };
            // Shown darkest to lightest, which reads better than the order the encoder found them in
            var sorted = (Color32[])gif.Palette.Clone();
            Array.Sort(sorted, (a, b) => (a.r * 3 + a.g * 6 + a.b).CompareTo(b.r * 3 + b.g * 6 + b.b));
            var cells = new Color32[columns * rows];
            for (int i = 0; i < entries; i++) cells[(rows - 1 - i / columns) * columns + i % columns] = sorted[i];
            paletteTexture.SetPixels32(cells);
            paletteTexture.Apply();
            previewClock = 0f;
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Capture Tools", "Looping GIFs from a frame-locked clock");

            PanelGUI.Header("Recording");
            GUI.enabled = state != State.Recording && state != State.Encoding;
            sizeIndex = PanelGUI.Toolbar(sizeIndex, new[] { "320×200", "400×250", "560×350" });
            rateIndex = PanelGUI.Toolbar(rateIndex, new[] { "10 fps", "20 fps", "25 fps" });
            paletteIndex = PanelGUI.Toolbar(paletteIndex, new[] { "16 colours", "64", "256" });
            dither = PanelGUI.Toggle("Floyd–Steinberg dithering", dither);
            supersample = PanelGUI.Toggle("Render at 2× and average (antialiasing)", supersample);
            GUI.enabled = true;

            switch (state)
            {
                case State.Recording:
                    PanelGUI.Value("Capturing", $"{received} / {frameCount} frames");
                    break;
                case State.Encoding:
                    PanelGUI.Value("Encoding", $"{progress:P0}");
                    if (PanelGUI.Button("Cancel"))
                    {
                        cancel.Cancel();
                        state = State.Live;
                    }
                    break;
                default:
                    if (PanelGUI.Button($"Record one {Period:0} s loop")) StartRecording();
                    break;
            }

            PanelGUI.Header("Motion");
            bool follow = PanelGUI.Toggle("Camera on the keyframed orbit", followPath);
            if (follow != followPath && state != State.Recording) followPath = follow;
            // Which block bobs with which ease: three to a row
            var legend = PanelGUI.Reserve(44f);
            for (int i = 0; i < Ease.All.Length; i++)
            {
                float cw = legend.width / 3f, ch = legend.height / 2f;
                var cell = new Rect(legend.x + i % 3 * cw, legend.y + i / 3 * ch, cw, ch);
                var old = GUI.color;
                GUI.color = Palette[i];
                GUI.DrawTexture(new Rect(cell.x, cell.y + ch * 0.25f, ch * 0.5f, ch * 0.5f), Texture2D.whiteTexture);
                GUI.color = old;
                GUI.Label(new Rect(cell.x + ch * 0.7f, cell.y, cw - ch * 0.7f, ch), Ease.All[i].ToString());
            }

            if (state == State.Done && result != null)
            {
                PanelGUI.Header("Result, read back from the file");
                if (result.Error != null) PanelGUI.Value("Error", result.Error, new Color(1f, 0.5f, 0.4f));
                else
                {
                    var gif = result.Gif;
                    float raw = gif.Width * gif.Height * 3f * gif.Frames.Count;
                    PanelGUI.Value("Frames · size", $"{gif.Frames.Count} · {gif.Width}×{gif.Height}");
                    PanelGUI.Value("File", $"{result.Bytes.Length / 1024f:0} KB ({result.Bytes.Length * 100f / raw:0.0} % of raw)");
                    PanelGUI.Value("Encoded in", $"{result.Milliseconds:0} ms, off the main thread");
                    PanelGUI.Value("Mean colour error", $"{result.MeanError:0.0} of 441");
                    if (preview != null && preview.Length > 0)
                    {
                        int f = (int)(previewClock * 100f / Mathf.Max(1, gif.Delays[0])) % preview.Length;
                        var area = PanelGUI.Reserve(400f * gif.Height / gif.Width);
                        GUI.DrawTexture(area, preview[f], ScaleMode.ScaleToFit);
                        var strip = PanelGUI.Reserve(10f * paletteTexture.height);
                        GUI.DrawTexture(strip, paletteTexture, ScaleMode.StretchToFill);
                    }
                    PanelGUI.Muted("Saved as " + Path.GetFileName(result.Path) + " in Application.persistentDataPath/Captures");
                }
            }
            PanelGUI.End();
        }
    }
}
