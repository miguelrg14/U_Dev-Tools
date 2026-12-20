// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using DevTools.Shared;
using UnityEngine;

namespace DevTools.AudioVisualiser
{
    /// <summary>
    ///     A synthesised track (or the microphone) analysed block by block with the project's own FFT: spectrum,
    ///     spectrogram, kick-band flux against its threshold, and the beats and tempo found in it
    /// </summary>
    [DemoScene("AV_AudioVisualiser")]
    public class AudioVisualiserDemo : MonoBehaviour
    {
        const int Rate = 44100, Hop = 512, Columns = 160;
        static readonly int[] Sizes = { 1024, 2048, 4096 };

        AudioSource source;
        Track track;
        float bpm = 120f, bpmDraft = 120f;
        int sizeIndex = 1;
        bool useWindow = true, useMic;
        float sensitivity = 2.5f;

        Analyser analyser;
        BeatDetector detector;
        long processed;          // samples analysed so far, counting every loop of the track
        long playhead;
        int lastTimeSamples;
        float clockStart;
        float[] micBuffer;
        AudioClip micClip;
        int micLast;

        readonly Queue<float[]> spectrogram = new Queue<float[]>();
        readonly List<(float flux, float threshold, bool beat)> fluxHistory = new List<(float, float, bool)>();
        float pulse;
        double lastBeatError = double.NaN;
        ShapeBatch shapes;
        readonly List<Vector3> line = new List<Vector3>();

        void Awake()
        {
            shapes = new ShapeBatch();
            source = gameObject.AddComponent<AudioSource>();
            source.loop = true;
            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out Camera2D camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                camera2D.View = new Rect(0f, -2.2f, 16f, 11.6f);
                cam.backgroundColor = new Color32(14, 15, 22, 255);
            }
            Restart();
        }

        void OnDestroy()
        {
            shapes?.Dispose();
            if (useMic) Microphone.End(null);
        }

        void Restart()
        {
            if (Microphone.IsRecording(null)) Microphone.End(null);
            source.Stop();
            analyser = new Analyser(Sizes[sizeIndex], Rate) { UseWindow = useWindow };
            detector = new BeatDetector { Sensitivity = sensitivity };
            spectrogram.Clear();
            fluxHistory.Clear();
            processed = playhead = 0;
            lastTimeSamples = 0;
            clockStart = Time.time;
            lastBeatError = double.NaN;

            if (useMic && Microphone.devices.Length > 0)
            {
                micClip = Microphone.Start(null, true, 2, Rate);
                micBuffer = new float[micClip.samples];
                micLast = 0;
                return;
            }
            useMic = false;
            track = Synth.Render(bpm, 16f, 5, Rate);
            var clip = AudioClip.Create("Synth", track.Samples.Length, 1, Rate, false);
            clip.SetData(track.Samples, 0);
            source.clip = clip;
            source.Play();
        }

        void Update()
        {
            float[] samples;
            if (useMic)
            {
                int position = Microphone.GetPosition(null);
                micClip.GetData(micBuffer, 0);
                int moved = position - micLast;
                if (moved < 0) moved += micBuffer.Length;
                micLast = position;
                playhead += moved;
                samples = micBuffer;
            }
            else
            {
                // Follow the audio clock; with no audio device, fall back to game time
                if (source.isPlaying && source.timeSamples != lastTimeSamples)
                {
                    int moved = source.timeSamples - lastTimeSamples;
                    if (moved < 0) moved += track.Samples.Length;
                    playhead += moved;
                    lastTimeSamples = source.timeSamples;
                }
                else if (!source.isPlaying || Time.time - clockStart > 0.5f && playhead == 0)
                    playhead = (long)((Time.time - clockStart) * Rate);
                samples = track.Samples;
            }

            // Every hop since the last frame, exactly as the tests run it
            int steps = 0;
            while (processed + Hop <= playhead && steps++ < 64)
            {
                processed += Hop;
                analyser.Analyse(samples, processed, true);
                double time = Analyser.BlockTime(processed, analyser.Size, Hop, Rate);
                bool beat = detector.Push(analyser.LowFlux, time, out double beatTime);
                fluxHistory.Add((analyser.LowFlux, detector.Threshold, false));
                if (beat)
                {
                    // The beat is the previous block
                    if (fluxHistory.Count >= 2) fluxHistory[fluxHistory.Count - 2] = (fluxHistory[^2].flux, fluxHistory[^2].threshold, true);
                    pulse = 1f;
                    if (!useMic) lastBeatError = NearestKickError(beatTime);
                }
                if (fluxHistory.Count > 400) fluxHistory.RemoveAt(0);
                var column = (float[])analyser.Bands.Clone();
                spectrogram.Enqueue(column);
                if (spectrogram.Count > Columns) spectrogram.Dequeue();
            }
            if (processed + Hop * 64 < playhead) processed = playhead; // fell far behind: skip ahead

            pulse = Mathf.Max(0f, pulse - Time.deltaTime * 4f);
            Draw();
        }

        double NearestKickError(double time)
        {
            double loop = track.Duration, t = time % loop;
            double best = double.MaxValue;
            foreach (double k in track.Kicks)
            foreach (double candidate in new[] { k, k + loop, k - loop })
                if (Math.Abs(candidate - t) < Math.Abs(best)) best = t - candidate;
            return best;
        }

        static Color Lin(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        static float Level(float magnitude) => Mathf.Clamp01((Analyser.Decibels(magnitude) + 72f) / 72f);

        static Color Heat(float v) => v < 0.5f
            ? Color.Lerp(new Color(0.05f, 0.05f, 0.15f), new Color(0.2f, 0.45f, 0.9f), v * 2f)
            : Color.Lerp(new Color(0.2f, 0.45f, 0.9f), new Color(1f, 0.85f, 0.4f), v * 2f - 1f);

        void Draw()
        {
            shapes.Clear();
            int bands = analyser.Bands.Length;

            // Spectrogram: time to the right, low notes at the bottom
            float cw = 16f / Columns, rh = 3.6f / bands;
            int x = Columns - spectrogram.Count;
            foreach (var column in spectrogram)
            {
                for (int b = 0; b < bands; b++)
                    shapes.FillRect(new Rect(x * cw, 5.2f + b * rh, cw + 0.002f, rh + 0.002f), Lin(Heat(Level(column[b]))));
                x++;
            }

            // Spectrum bars, log frequency, dB height
            float bw = 10.5f / bands;
            for (int b = 0; b < bands; b++)
            {
                float h = Level(analyser.Bands[b]) * 4.2f;
                bool kick = analyser.BandEdges[b] < Analyser.LowTo;
                var c = kick ? new Color(1f, 0.55f, 0.3f) : new Color(0.35f, 0.7f, 1f);
                shapes.FillRect(new Rect(b * bw + 0.02f, 0.3f, bw - 0.04f, h + 0.02f), Lin(c));
            }

            // Kick-band flux against the detector's threshold, beats marked
            float peak = 0.01f;
            foreach (var f in fluxHistory) peak = Mathf.Max(peak, f.flux, f.threshold);
            float fx = 16f / 400f;
            int start = 400 - fluxHistory.Count;
            line.Clear();
            for (int i = 0; i < fluxHistory.Count; i++) line.Add(new Vector3((start + i) * fx, -2f + fluxHistory[i].flux / peak * 1.8f));
            shapes.ThickPolyline(line, 0.03f, Lin(new Color(1f, 0.6f, 0.35f)));
            line.Clear();
            for (int i = 0; i < fluxHistory.Count; i++) line.Add(new Vector3((start + i) * fx, -2f + fluxHistory[i].threshold / peak * 1.8f));
            shapes.ThickPolyline(line, 0.015f, Lin(new Color(1f, 1f, 1f, 0.45f)));
            for (int i = 0; i < fluxHistory.Count; i++)
                if (fluxHistory[i].beat) shapes.Disc(new Vector3((start + i) * fx, -2f + fluxHistory[i].flux / peak * 1.8f), 0.07f, Lin(Color.white));

            // A ring that jumps on every beat
            var centre = new Vector3(13.4f, 2.4f);
            shapes.Disc(centre, 0.6f + pulse * 0.9f, Lin(new Color(1f, 0.55f, 0.3f, 0.15f + pulse * 0.6f)), 48);
            shapes.Disc(centre, 0.45f + pulse * 0.25f, Lin(new Color(1f, 0.8f, 0.55f)), 48);
            shapes.Render();
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Audio Visualiser", "Own FFT, onsets and tempo");
            PanelGUI.Header("Source");
            int src = PanelGUI.Toolbar(useMic ? 1 : 0, new[] { "Synth track", Microphone.devices.Length > 0 ? "Microphone" : "No microphone" });
            if ((src == 1) != useMic && (src == 0 || Microphone.devices.Length > 0))
            {
                useMic = src == 1;
                Restart();
            }
            if (!useMic)
            {
                // A new track is rendered once the slider is let go
                bpmDraft = Mathf.Round(PanelGUI.Slider("Track tempo", bpmDraft, 80f, 160f, "0 BPM"));
                if (!Mathf.Approximately(bpmDraft, bpm) && GUIUtility.hotControl == 0)
                {
                    bpm = bpmDraft;
                    Restart();
                }
            }

            PanelGUI.Header("Beats");
            float tempo = detector.Tempo();
            PanelGUI.Value("Tempo found", tempo > 0f ? $"{tempo:0.0} BPM" : "listening…");
            if (!useMic)
            {
                PanelGUI.Value("Tempo played", $"{bpm:0} BPM");
                PanelGUI.Value("Last beat vs its kick", double.IsNaN(lastBeatError) ? "—" : $"{lastBeatError * 1000:+0.0;-0.0} ms");
            }
            PanelGUI.Value("Beats", $"{detector.Beats.Count}");
            float s = PanelGUI.Slider("Sensitivity (σ above the mean)", sensitivity, 1f, 4f);
            if (!Mathf.Approximately(s, sensitivity))
            {
                sensitivity = s;
                detector.Sensitivity = s;
            }

            PanelGUI.Header("Spectrum");
            int size = PanelGUI.Toolbar(sizeIndex, new[] { "1024", "2048", "4096" });
            bool window = PanelGUI.Toggle("Hann window", useWindow);
            if (size != sizeIndex || window != useWindow)
            {
                sizeIndex = size;
                useWindow = window;
                analyser = new Analyser(Sizes[sizeIndex], Rate) { UseWindow = useWindow };
            }
            PanelGUI.Value("Bin width · window", $"{analyser.BinHz:0.0} Hz · {analyser.Size * 1000f / Rate:0} ms");
            PanelGUI.Value("Kick band", $"{Analyser.LowFrom:0}–{Analyser.LowTo:0} Hz (orange)");
            PanelGUI.Muted("Top: spectrogram. Middle: spectrum, dB on a log frequency axis. Bottom: kick-band flux, the white line is the threshold, dots are beats.");
            PanelGUI.End();
        }
    }
}
