// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DevTools.Ecs
{
    /// <summary> Sparks by the hundred thousand on an entity component system, and what its memory looks like meanwhile </summary>
    [DemoScene("EC_Ecs")]
    public class EcsDemo : MonoBehaviour
    {
        static readonly int[] Counts = { 10_000, 100_000, 300_000, 1_000_000 };
        static readonly string[] CountNames = { "10 k", "100 k", "300 k", "1 M" };
        const int ImageX = 960, ImageY = 540, MapX = 960, BarX = 5, BarY = 11;

        Epidemic epidemic;
        int count = 1;
        bool paused, allCores = true;
        float drawMs, stepMs;
        float[] race;
        int raced;

        readonly ushort[] red = new ushort[ImageX * ImageY], green = new ushort[ImageX * ImageY], blue = new ushort[ImageX * ImageY];
        readonly Color32[] pixels = new Color32[ImageX * ImageY];
        readonly byte[] tone = new byte[1024];
        Texture2D image, map;
        Color32[] mapPixels = Array.Empty<Color32>();
        Rect view;
        GUIStyle small;

        static readonly Color32 Paper = new Color32(16, 18, 25, 255), Empty = new Color32(38, 42, 54, 255);

        static Color32 Tint(ulong mask) =>
            (mask & Component.Mask<Burning>()) != 0 ? new Color32(255, 128, 40, 255) : (mask & Component.Mask<Immune>()) != 0 ? new Color32(150, 105, 235, 255) : new Color32(70, 165, 225, 255);

        static string Named(ulong mask) => (mask & Component.Mask<Burning>()) != 0 ? "Burning" : (mask & Component.Mask<Immune>()) != 0 ? "Immune" : "Healthy";

        void Awake()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color32(14, 15, 21, 255);
            }
            image = new Texture2D(ImageX, ImageY, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            // Light adds up fast where many sparks share a pixel: a curve keeps the crowd from turning plain white
            for (int i = 0; i < tone.Length; i++) tone[i] = (byte)(255 * (1 - Mathf.Exp(-i / 150f)));
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-ecCount");
            if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int asked)) count = Mathf.Clamp(asked, 0, 3);
            Restart();
            if (Array.IndexOf(args, "-ecRace") >= 0) RunRace();
        }

        void OnDestroy()
        {
            Destroy(image);
            Destroy(map);
        }

        void Restart()
        {
            epidemic = new Epidemic(Counts[count], 1);
            epidemic.Touch(500, 520, 45, false);
            epidemic.Touch(1180, 330, 30, false);
        }

        void RunRace()
        {
            Race.Run(1000, 3); // the first time also compiles the code
            raced = Counts[count];
            race = Race.Run(raced, 9);
        }

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Restart();
            var mouse = LabInput.MousePosition;
            var on = new Vector2(mouse.x, Screen.height - mouse.y);
            if (!LabInput.MouseOverPanel && view.Contains(on) && (LabInput.LeftHeld || LabInput.RightHeld))
            {
                float x = (on.x - view.x) / view.width * Epidemic.Width, y = (view.yMax - on.y) / view.height * Epidemic.Height;
                epidemic.Touch(x, y, LabInput.LeftHeld ? 25 : 45, !LabInput.LeftHeld);
            }
            var watch = Stopwatch.StartNew();
            epidemic.Spread = allCores;
            if (!paused) epidemic.Step(Mathf.Min(Time.deltaTime, 1 / 30f));
            stepMs = Mathf.Lerp(stepMs, (float)watch.Elapsed.TotalMilliseconds, 0.1f);
            watch.Restart();
            Paint();
            PaintMap();
            drawMs = Mathf.Lerp(drawMs, (float)watch.Elapsed.TotalMilliseconds, 0.1f);
        }

        /// <summary> A dot of light for each spark. Drawing asks the same query as moving, chunk by chunk </summary>
        void Paint()
        {
            Array.Clear(red, 0, red.Length);
            Array.Clear(green, 0, green.Length);
            Array.Clear(blue, 0, blue.Length);
            int level = Mathf.Clamp(16_000_000 / Mathf.Max(1, epidemic.World.Count), 24, 250);
            const float sx = ImageX / Epidemic.Width, sy = ImageY / Epidemic.Height;
            epidemic.Everyone.Each((chunk, _) =>
            {
                Color32 tint = Tint(chunk.Archetype.Mask);
                bool hot = chunk.Has<Burning>();
                int k = hot ? level * 2 : level;
                ushort r = (ushort)(tint.r * k >> 8), g = (ushort)(tint.g * k >> 8), b = (ushort)(tint.b * k >> 8);
                var p = chunk.Get<Position>();
                for (int i = 0; i < chunk.Count; i++)
                {
                    int x = (int)(p[i].X * sx), y = (int)(p[i].Y * sy);
                    if ((uint)x >= ImageX || (uint)y >= ImageY) continue;
                    int at = y * ImageX + x;
                    red[at] += r;
                    green[at] += g;
                    blue[at] += b;
                }
            });
            Threads.For(0, ImageY, y =>
            {
                for (int i = y * ImageX, end = i + ImageX; i < end; i++)
                    pixels[i] = new Color32((byte)Math.Max(Paper.r, tone[Math.Min(1023, (int)red[i])]), (byte)Math.Max(Paper.g, tone[Math.Min(1023, (int)green[i])]), (byte)Math.Max(Paper.b, tone[Math.Min(1023, (int)blue[i])]), 255);
            });
            image.SetPixels32(pixels);
            image.Apply(false);
        }

        /// <summary> Every chunk as a bar, filled as far as it is full: one that is not can only be the last of its archetype </summary>
        void PaintMap()
        {
            int chunks = 0, perRow = MapX / BarX;
            foreach (var a in epidemic.World.Archetypes) chunks += a.Chunks.Count;
            int rows = Mathf.Max(3, (chunks + perRow - 1) / perRow), height = rows * BarY;
            if (map == null || map.height < height || map.height > height + 6 * BarY)
            {
                Destroy(map);
                height += 2 * BarY;
                map = new Texture2D(MapX, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                mapPixels = new Color32[MapX * height];
            }
            Color32 back = new Color32(14, 15, 21, 255);
            for (int i = 0; i < mapPixels.Length; i++) mapPixels[i] = back;
            int n = 0;
            foreach (var a in epidemic.World.Archetypes)
            {
                var tint = Tint(a.Mask);
                foreach (var chunk in a.Chunks)
                {
                    int x0 = n % perRow * BarX, y0 = map.height - (n / perRow + 1) * BarY;
                    int full = Mathf.CeilToInt((BarY - 2) * chunk.Count / (float)a.Capacity);
                    for (int y = 0; y < BarY - 2; y++)
                        for (int x = 0; x < BarX - 1; x++) mapPixels[(y0 + y) * MapX + x0 + x] = y < full ? tint : Empty;
                    n++;
                }
            }
            map.SetPixels32(mapPixels);
            map.Apply(false);
        }

        void OnGUI()
        {
            GUI.depth = 10;
            float scale = OverlayScale.Current, pad = 14 * scale;
            small ??= new GUIStyle(GUI.skin.label) { wordWrap = false };
            small.fontSize = Mathf.RoundToInt(13 * scale);
            small.normal.textColor = new Color(0.72f, 0.76f, 0.86f);
            float left = PanelGUI.LeftInset + pad, right = Screen.width - PanelGUI.ScreenWidth - pad, line = 24 * scale;
            float width = right - left, mapHeight = width * map.height / MapX;
            float tall = Mathf.Min(width * ImageY / ImageX, Screen.height - mapHeight - line - pad * 3);
            float top = Mathf.Max(pad, (Screen.height - tall - mapHeight - line) / 2 - pad);
            view = new Rect(left + (width - tall * ImageX / ImageY) / 2, top, tall * ImageX / ImageY, tall);
            GUI.DrawTexture(view, image);
            int chunks = 0;
            foreach (var a in epidemic.World.Archetypes) chunks += a.Chunks.Count;
            GUI.Label(new Rect(left, view.yMax + 4 * scale, width, line), $"Memory: {chunks} chunks of 16 KB, one bar each, in the colour of its archetype", small);
            GUI.DrawTexture(new Rect(left, view.yMax + line + 4 * scale, width, mapHeight), map);
            GUI.depth = 0;

            PanelGUI.Begin();
            PanelGUI.Title("Entity Component System", "Data kept the way it is read");
            PanelGUI.Header("Sparks");
            int picked = PanelGUI.Toolbar(count, CountNames);
            if (picked != count)
            {
                count = picked;
                Restart();
            }
            epidemic.Catch = PanelGUI.Slider("Catches fire", epidemic.Catch, 0, 4, "0.0");
            epidemic.BurnTime = PanelGUI.Slider("Burns for", epidemic.BurnTime, 0.5f, 6, "0.0 s");
            epidemic.ImmuneTime = PanelGUI.Slider("Immune for", epidemic.ImmuneTime, 0, 20, "0 s");
            epidemic.Deaths = PanelGUI.Slider("Do not survive", epidemic.Deaths, 0, 1, "0 %");
            if (Threads.Available) allCores = PanelGUI.Toggle("Use every core", allCores);
            paused = PanelGUI.Toggle("Pause", paused);

            PanelGUI.Header("Archetypes");
            foreach (var a in epidemic.World.Archetypes)
                PanelGUI.Value($"{Named(a.Mask)}  ·  {a.Capacity} a chunk", $"{a.Count:N0}", ((Color)Tint(a.Mask)).gamma);
            PanelGUI.Muted("Catching fire gives a spark a component, which moves it to another archetype. Whoever was last fills the hole.");

            PanelGUI.Header("This frame");
            PanelGUI.Value("Move", $"{epidemic.MoveMs:0.00} ms");
            PanelGUI.Value("Catch fire", $"{epidemic.SpreadMs:0.00} ms");
            PanelGUI.Value("Burn and heal", $"{epidemic.BurnMs:0.00} ms");
            PanelGUI.Value($"Make {epidemic.Changes:N0} changes", $"{epidemic.ChangeMs:0.00} ms");
            PanelGUI.Value("All systems · draw", $"{stepMs:0.0} · {drawMs:0.0} ms");

            PanelGUI.Header("The same without it");
            if (PanelGUI.Button($"Move {CountNames[count]} in four ways")) RunRace();
            if (race != null)
            {
                float worst = Mathf.Max(race);
                for (int i = 0; i < race.Length; i++)
                {
                    if (i == 3 && !Threads.Available) continue;
                    PanelGUI.Value(Race.Names[i], $"{race[i]:0.00} ms  ·  ×{worst / Mathf.Max(1e-4f, race[i]):0.0}");
                }
                PanelGUI.Muted($"One frame of {raced:N0}, the middle of nine.");
            }
            PanelGUI.End();
        }
    }
}
