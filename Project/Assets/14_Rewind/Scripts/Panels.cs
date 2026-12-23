// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using DevTools.Shared;

namespace DevTools.Rewind
{
    // ───────────────────────────── On screen: bar, list, inspector and timeline ─────────────────────────────
    public partial class RewindDemo
    {
        static readonly Color Back = new Color(0.055f, 0.065f, 0.095f, 0.96f), Raised = new Color(0.11f, 0.13f, 0.18f), Lit = new Color(0.16f, 0.22f, 0.34f), Faint = new Color(0.56f, 0.6f, 0.7f),
            Bright = new Color(0.95f, 0.97f, 1f), Amber = new Color(1f, 0.79f, 0.3f), Good = new Color(0.5f, 0.86f, 0.56f), Bad = new Color(1f, 0.45f, 0.4f), Accent = new Color(0.38f, 0.75f, 0.92f), Violet = new Color(0.76f, 0.58f, 1f);
        static readonly Color[] LaneColours = { new Color(0.4f, 0.8f, 0.95f), new Color(1f, 0.75f, 0.35f), new Color(0.6f, 0.88f, 0.5f), new Color(0.95f, 0.55f, 0.75f) };

        GUIStyle small, bold, right, head, box, button, wrap, centre;
        float styled = -1f, listScroll, scrub = -1f, panFrom = float.NaN;
        readonly GUIContent content = new GUIContent();

        static float K => OverlayScale.Current;
        // in a narrow window the help lies over the tool instead of squeezing it
        float Left => Screen.width < 1500 ? 0f : PanelGUI.LeftInset;
        bool Covered(Vector2 gui) => Screen.width < 1500 && gui.x < PanelGUI.LeftInset && gui.y < Screen.height - Foot;
        float Inspector => Mathf.Round(344f * K);
        float ListWide => Screen.width - Left - Inspector > 640f * K ? Mathf.Round(172f * K) : 0f;
        float Top => Mathf.Round(44f * K);
        float Foot => Mathf.Round(54f * K);
        float Below => Mathf.Round(Mathf.Clamp(Screen.height * 0.3f, 196f, 330f * K));
        Rect World => new Rect(Left + ListWide, Top, Screen.width - Left - ListWide - Inspector, Screen.height - Top - Below - Foot);
        Rect Timeline => new Rect(Left + 6f * K, Screen.height - Foot - Below, Screen.width - Inspector - Left - 12f * K, Below);

        void Styles()
        {
            if (styled == K && small != null) return;
            styled = K;
            small = new GUIStyle(LabSkin.Label(14f, K, FontStyle.Normal, Color.white, TextAnchor.MiddleLeft)) { wordWrap = false, clipping = TextClipping.Clip, richText = false, padding = new RectOffset(), margin = new RectOffset() };
            bold = new GUIStyle(small) { fontStyle = FontStyle.Bold };
            right = new GUIStyle(small) { alignment = TextAnchor.MiddleRight };
            centre = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            head = new GUIStyle(bold) { fontSize = OverlayScale.Font(12.5f, K) };
            wrap = new GUIStyle(small) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            box = new GUIStyle(GUI.skin.textField) { fontSize = small.fontSize, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, wordWrap = false };
            button = new GUIStyle(GUI.skin.button) { fontSize = small.fontSize, wordWrap = false, padding = new RectOffset(4, 4, 0, 0), margin = new RectOffset(), alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
        }

        float Wide(string s, GUIStyle style) { content.text = s; return style.CalcSize(content).x; }

        void Write(Rect r, string s, Color c, GUIStyle style = null)
        {
            if (Event.current.type != EventType.Repaint) return;
            style ??= small;
            style.normal.textColor = c;
            content.text = s;
            style.Draw(r, content, false, false, false, false);
        }

        static void Fill(Rect r, Color c) { if (Event.current.type == EventType.Repaint) { var was = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = was; } }

        bool Button(Rect r, string s, bool on = false)
        {
            LabSkin.DrawRounded(r, 5f * K, on ? Lit : Raised);
            if (r.Contains(Event.current.mousePosition)) LabSkin.DrawRounded(r, 5f * K, new Color(1f, 1f, 1f, 0.07f));
            Write(r, s, on ? Bright : LabSkin.Text, centre);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void OnGUI()
        {
            GUI.skin = LabSkin.Get(K);
            Styles();
            var e = Event.current;
            if ((e.isMouse || e.type == EventType.ScrollWheel) && Covered(e.mousePosition)) e.Use(); // the help is on top
            track.Update(session.Tape);
            if (session.Ghost != null) ghost.Update(session.Ghost);
            Names();
            Bar();
            if (ListWide > 0f) Objects();
            Fields();
            Lanes();
            // the help lies over the tool here: something solid behind it, or both would be read at once
            if (Screen.width < 1500 && PanelGUI.LeftInset > 0f) Fill(new Rect(0f, 0f, PanelGUI.LeftInset, Screen.height - Foot), new Color(0.05f, 0.06f, 0.09f));
            Transport();
        }

        // ───────────────────────────── Over the world ─────────────────────────────

        void Tag(float x, float y, string s, Color c)
        {
            if (cam == null) return;
            var p = cam.WorldToScreenPoint(new Vector3(x, y, 0f));
            float w = Wide(s, small) + 10f * K, h = 17f * K;
            var r = new Rect(p.x - w * 0.5f, Screen.height - p.y - h * 0.5f, w, h);
            if (!World.Overlaps(r)) return;
            LabSkin.DrawRounded(r, 5f * K, new Color(0.08f, 0.07f, 0.1f, 0.72f));
            Write(r, s, c, centre);
        }

        void Names()
        {
            foreach (var s in market.Stalls) Tag(s.X, s.Y - s.Front * 1.95f, s.Name + "  " + s.Till, s.Name == session.Recorder.Objects[picked].Name ? Amber : Bright);
            foreach (var w in market.Walkers)
                if ((w.Id == picked || w is Guard || w is Thief) && !(w is Thief t && t.Hidden) && !(w is Shopper s && s.Doing == Doing.Home)) Tag(w.X, w.Y + 0.85f, w.Name, w.Id == picked ? Amber : Bright);
        }

        // ───────────────────────────── Top bar ─────────────────────────────

        void Bar()
        {
            var bar = new Rect(Left, 0f, Screen.width - Inspector - Left, Top);
            Fill(bar, Back);
            float x = bar.x + 12f * K;
            Write(new Rect(x, 0f, 90f * K, Top), "REWIND", Accent, bold); x += Wide("REWIND", bold) + 14f * K;
            string mode = direction < 0 ? "REVERSE" : direction > 0 ? (AtHead ? (session.BranchedAt >= 0 ? "LIVE BRANCH" : "LIVE") : "REPLAY") : "PAUSED";
            float mw = Wide(mode, head) + 18f * K;
            var chip = new Rect(x, 9f * K, mw, Top - 18f * K);
            LabSkin.DrawRounded(chip, 6f * K, direction > 0 && AtHead ? new Color(0.45f, 0.16f, 0.18f) : Lit);
            Write(new Rect(chip.x + 9f * K, chip.y, mw, chip.height), mode, Bright, head); x = chip.xMax + 14f * K;
            string at = "tick " + session.Now + "  ·  " + (session.Now / (float)Market.Rate).ToString("0.00") + " s";
            Write(new Rect(x, 0f, 220f * K, Top), at, Bright); x += Wide(at, small) + 20f * K;
            var r = session.Recorder;
            string cost = (session.Tape.Used / 1024f).ToString("0") + " of " + (session.Tape.Budget / 1024) + " KB  ·  " + r.BytesPerObjectSecond(Market.Rate).ToString("0") + " B per object and second  ·  " + r.Ratio.ToString("0.0") + "x smaller than raw  ·  " + recordMicros.ToString("0") + " us to play and record a tick";
            if (x + Wide(cost, small) > bar.xMax - 8f * K) cost = (session.Tape.Used / 1024f).ToString("0") + " KB  ·  " + r.Ratio.ToString("0.0") + "x smaller than raw";
            if (x + Wide(cost, small) <= bar.xMax - 8f * K) Write(new Rect(bar.x, 0f, bar.width - 12f * K, Top), cost, Faint, right);
        }

        // ───────────────────────────── Objects ─────────────────────────────

        void Objects()
        {
            var area = new Rect(Left, Top, ListWide, Screen.height - Top - Below - Foot);
            Fill(area, Back);
            var r = session.Recorder;
            float row = 21f * K, total = r.Objects.Count * row + 24f * K;
            var e = Event.current;
            if (e.type == EventType.ScrollWheel && area.Contains(e.mousePosition)) { listScroll += e.delta.y * 12f; e.Use(); }
            listScroll = Mathf.Clamp(listScroll, 0f, Mathf.Max(0f, total - area.height));
            GUI.BeginClip(area);
            Write(new Rect(10f * K, 4f * K - listScroll, area.width, 18f * K), "OBJECTS  " + r.Objects.Count, Accent, head);
            var now = track[session.Now];
            for (int o = 0; o < r.Objects.Count; o++)
            {
                var line = new Rect(4f * K, 24f * K + o * row - listScroll, area.width - 8f * K, row - 1f);
                if (line.yMax < 0f || line.y > area.height) continue;
                if (o == picked) LabSkin.DrawRounded(line, 5f * K, Lit);
                var w = market.Of(o);
                var dot = w != null ? MarketView.Of(w, w.Id) : o == 0 ? Faint : new Color(0.8f, 0.6f, 0.4f);
                LabSkin.DrawRounded(new Rect(line.x + 6f * K, line.center.y - 4f * K, 8f * K, 8f * K), 4f * K, dot);
                Write(new Rect(line.x + 20f * K, line.y, 90f * K, line.height), r.Objects[o].Name, o == picked ? Bright : LabSkin.Text);
                Write(new Rect(line.x, line.y, line.width - 6f * K, line.height), Status(o, w), Faint, right);
                bool wrote = false;
                foreach (var c in r.Objects[o].Channels) if (r.Channels[c].Kind == Kind.Int && now.Writers[c] != 0 && r.Channels[c].Name != "tick") wrote = true;
                if (wrote) Fill(new Rect(line.x, line.y + 3f * K, 2f * K, line.height - 6f * K), Amber);
                if (GUI.Button(line, GUIContent.none, GUIStyle.none)) Pick(o);
            }
            GUI.EndClip();
        }

        string Status(int o, Walker w)
        {
            switch (w)
            {
                case Shopper s: return s.Doing == Doing.Home ? "home" : s.Coins + " c";
                case Thief t: return t.Jailed ? "jailed" : t.Hidden ? "hidden" : t.Doing.ToString().ToLowerInvariant();
                case Guard g: return g.Target >= 0 ? "chasing" : "patrol";
                default: return o == 0 ? "" : market.Stalls[o - 1].Till + " c";
            }
        }

        // ───────────────────────────── Fields ─────────────────────────────

        /// <summary> A value as a person would say it: names for those that point at an object </summary>
        string Value(int channel, double v)
        {
            var r = session.Recorder;
            var c = r.Channels[channel];
            int i = (int)v;
            if (c.Kind == Kind.Bool) return v != 0 ? "yes" : "no";
            if (c.Kind != Kind.Int) return v.ToString("0.00");
            var w = market.Of(c.Object);
            if (c.Name == "doing") return w is Thief ? ((Prowl)i).ToString() : ((Doing)i).ToString();
            if (c.Name == "target" || c.Name == "serving" || c.Name == "mark" || c.Name == "victim") return i >= 0 && i < r.Objects.Count ? r.Objects[i].Name : "none";
            if (c.Name == "goal" && w is Shopper s && s.Doing != Doing.Leaving && i >= 0 && i < market.Stalls.Length) return market.Stalls[i].Name;
            return i.ToString();
        }

        void Fields()
        {
            var area = new Rect(Screen.width - Inspector, 0f, Inspector, Screen.height);
            Fill(area, Back);
            Fill(new Rect(area.x, 0f, 1f, area.height), Raised);
            var r = session.Recorder;
            var obj = r.Objects[picked];
            int now = session.Now;
            var view = session.View;
            view.At(session.Tape, now);
            session.Differences(now, differ);
            var old = session.Ghost != null && differ.Count >= 0 ? session.GhostAt(now) : null;

            float x = area.x + 10f * K, w = area.width - 20f * K, y = 6f * K, row = 18.5f * K;
            Write(new Rect(x, y, w, 24f * K), obj.Name, Bright, bold);
            if (session.Ghost != null) Write(new Rect(x, y, w, 24f * K), differ.Count + " fields differ from ghost", differ.Count > 0 ? Violet : Faint, right);
            y += 26f * K;
            float c1 = w * 0.19f, c2 = w * 0.28f, c3 = w * 0.19f;
            Write(new Rect(x, y, c1, row), "field", Faint, head); Write(new Rect(x + c1, y, c2, row), "value", Faint, head);
            Write(new Rect(x + c1 + c2, y, c3, row), old != null ? "ghost" : "before", Faint, head); Write(new Rect(x + c1 + c2 + c3, y, w - c1 - c2 - c3, row), "written by", Faint, head);
            y += row;
            foreach (int c in obj.Channels)
            {
                var line = new Rect(x - 4f * K, y, w + 8f * K, row - 1f);
                bool changed = view.Values[c] != view.Before[c];
                if (c == field) Fill(line, Lit); else if (changed) Fill(line, new Color(0.35f, 0.26f, 0.06f, 0.6f));
                Write(new Rect(x, y, c1 - 2f, row), r.Channels[c].Name, lanes.Contains(c) ? LaneColours[lanes.IndexOf(c)] : LabSkin.Text);
                Write(new Rect(x + c1, y, c2 - 4f, row), Value(c, view.Values[c]), changed ? Amber : Bright, bold);
                if (old != null) Write(new Rect(x + c1 + c2, y, c3 - 4f, row), Value(c, old.Values[c]), old.Codes[c] != view.Codes[c] ? Violet : Faint);
                else if (changed) Write(new Rect(x + c1 + c2, y, c3 - 4f, row), Value(c, view.Before[c]), Faint);
                int t = track.Written(c, now, -1);
                if (t >= 0)
                {
                    string by = r.Writers[track[t].Writers[c]];
                    Write(new Rect(x + c1 + c2 + c3, y, w - c1 - c2 - c3, row), by, t == now ? Amber : Faint);
                }
                if (GUI.Button(line, GUIContent.none, GUIStyle.none)) Lane(c);
                y += row;
            }
            y += 3f * K;
            float h = 24f * K, gap = 4f * K, third = (w - gap * 2f) / 3f;
            if (field >= 0 && r.Channels[field].Object == picked)
            {
                int t = track.Written(field, now, -1);
                Write(new Rect(x, y, w, row), r.Title(field) + (t >= 0 ? " last written on tick " + t : " not written yet"), Faint);
                y += row;
                if (Button(new Rect(x, y, third, h), "< change")) Change(-1);
                if (Button(new Rect(x + third + gap, y, third, h), "change >")) Change(1);
                if (Button(new Rect(x + (third + gap) * 2f, y, third, h), "ask changed")) { question = "changed(" + r.Title(field) + ")"; investigating = -1; Ask(); }
                y += h;
            }
            else { Write(new Rect(x, y, w, row), "Click a field: graph, history, who wrote it", Faint); y += row; }

            // ─── questions over time
            y += 8f * K;
            Write(new Rect(x, y, w, row), "ASK THE RECORDING", Accent, head); y += row;
            GUI.SetNextControlName("ask");
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && GUI.GetNameOfFocusedControl() == "ask") { investigating = -1; Ask(); Jump(1); GUIUtility.keyboardControl = 0; e.Use(); }
            question = GUI.TextField(new Rect(x, y, w, 26f * K), question, 200, box);
            y += 26f * K + gap;
            float quarter = (w - gap * 3f) / 4f;
            if (Button(new Rect(x, y, quarter, h), "Ask")) { investigating = -1; Ask(); Jump(1); GUIUtility.keyboardControl = 0; }
            if (Button(new Rect(x + quarter + gap, y, quarter, h), "< prev (P)")) Jump(-1);
            if (Button(new Rect(x + (quarter + gap) * 2f, y, quarter, h), "next (N) >")) Jump(1);
            string count = search == null ? "" : search.Matches.Count == 0 ? "no match" : matchAt >= 0 ? (matchAt + 1) + " of " + search.Matches.Count : search.Matches.Count + " matches";
            Write(new Rect(x + (quarter + gap) * 3f, y, quarter, h), count, search != null && search.Matches.Count > 0 ? Amber : Faint, centre);
            y += h;
            if (complaint != null) { Write(new Rect(x, y, w, row * 1.9f), complaint, Bad, wrap); y += row * 1.9f; }

            // ─── the cases
            y += 8f * K;
            Write(new Rect(x, y, w, row), "THREE REPORTS FROM THE TESTERS", Accent, head); y += row;
            for (int i = 0; i < 3; i++)
                if (Button(new Rect(x + (third + gap) * i, y, third, h), i == 0 ? "1  The wall" : i == 1 ? "2  The coins" : "3  The guard", investigating == i)) Hunt(i);
            y += h + gap;
            if (investigating >= 0)
            {
                float tall = wrap.CalcHeight(new GUIContent(Cases.Reports[investigating]), w);
                Write(new Rect(x, y, w, tall), Cases.Reports[investigating], Faint, wrap); y += tall + gap;
                if (proof != null)
                {
                    tall = wrap.CalcHeight(new GUIContent(proof), w - 16f * K) + 10f * K;
                    LabSkin.DrawRounded(new Rect(x, y, w, tall), 5f * K, broken[investigating] ? new Color(0.28f, 0.1f, 0.11f) : new Color(0.09f, 0.24f, 0.15f));
                    Write(new Rect(x + 8f * K, y + 5f * K, w - 16f * K, tall), proof, Bright, wrap); y += tall + gap;
                }
                if (Button(new Rect(x, y, w, h), broken[investigating] ? "Record again with this bug fixed" : "Put the bug back")) Fix(investigating);
                y += h;
            }

            // ─── going back, and repeating
            y += 8f * K;
            float half = (w - gap) / 2f;
            Write(new Rect(x, y, w, row), "DOES IT REPEAT?", Accent, head); y += row;
            if (Button(new Rect(x, y, half, h), "Plant: outside dice", market.OutsideDice)) Plant(market.OutsideDice ? 0 : 1);
            if (Button(new Rect(x + half + gap, y, half, h), "Plant: loose order", market.LooseOrder)) Plant(market.LooseOrder ? 0 : 2);
            y += h + gap;
            if (Button(new Rect(x, y, half, h), "Run again and check")) Check();
            if (Button(new Rect(x + half + gap, y, half, h), "Compare both here")) CompareWays();
            y += h + gap;
            Write(new Rect(x, y, w * 0.3f, h), "Go back by", Faint);
            if (Button(new Rect(x + w * 0.3f, y, w * 0.34f, h), "restoring", !session.RunAgain)) { session.RunAgain = false; Seek(session.Now); }
            if (Button(new Rect(x + w * 0.64f + gap, y, w * 0.36f - gap, h), "running again", session.RunAgain)) { session.RunAgain = true; Seek(session.Now); }
            y += h;
            Write(new Rect(x, y, w, row), "the last jump took " + seekMillis.ToString("0.00") + " ms", Faint); y += row;
            string says = checkSays ?? compareSays;
            if (compareSays != null && checkSays != null) says = checkSays + "\n" + compareSays;
            if (says != null) { float tall = wrap.CalcHeight(new GUIContent(says), w); Write(new Rect(x, y, w, tall), says, says.StartsWith("They part") ? Bad : LabSkin.Text, wrap); }
        }

        void Change(int way)
        {
            int t = track.Written(field, way < 0 ? session.Now - 1 : session.Now, way);
            if (t < 0) { Say("No " + (way < 0 ? "earlier" : "later") + " change."); return; }
            direction = 0; Seek(t); Show(t);
        }

        // ───────────────────────────── Transport ─────────────────────────────

        void Transport()
        {
            var strip = new Rect(0f, Screen.height - Foot, Screen.width - Inspector, Foot);
            float x = Mathf.Max(Left + 8f * K, 292f * K), y = strip.y + 12f * K, h = Foot - 22f * K;
            Fill(new Rect(Left, strip.y, strip.width - Left, strip.height), Back);
            float room = strip.xMax - x - 8f * K, unit = Mathf.Min(1f, room / (640f * K));
            bool Key(string s, float wide, bool on = false) { var r = new Rect(x, y, wide * K * unit, h); x = r.xMax + 4f * K; return Button(r, s, on); }
            if (Key("|<", 36f)) Step(-1000000);
            if (Key("reverse (J)", 84f, direction < 0)) direction = direction < 0 ? 0 : -1;
            if (Key("< 1", 36f)) Step(-1);
            if (Key(direction > 0 ? "pause" : "play", 56f, direction > 0)) direction = direction > 0 ? 0 : 1;
            if (Key("1 >", 36f)) Step(1);
            if (Key(">|", 36f)) Step(1000000);
            if (Key(Speeds[speed] + "x (M)", 62f, speed != 0)) speed = (speed + 1) % Speeds.Length;
            if (Key("branch here (B)", 118f, session.BranchedAt >= 0)) Branch();
            if (Key("copy", 46f)) { GUIUtility.systemCopyBuffer = Archive.Text(session.Recorder, session.Tape); Say("Copied: " + GUIUtility.systemCopyBuffer.Length.ToString("N0") + " characters, with version and checksum."); }
            if (Key("paste", 46f)) Open(GUIUtility.systemCopyBuffer);
            if (Key("save", 46f)) { System.IO.File.WriteAllText(SavePath, Archive.Text(session.Recorder, session.Tape)); Say("Saved to " + SavePath); }
            if (Key("load", 46f)) { if (System.IO.File.Exists(SavePath)) Open(System.IO.File.ReadAllText(SavePath)); else Say("Nothing saved yet."); }
            if (told != null && Time.unscaledTime < toldUntil)
            {
                float w = Mathf.Min(Wide(told, small) + 20f * K, World.width - 12f * K);
                var r = new Rect(World.center.x - w / 2f, World.yMax - 30f * K, w, 24f * K);
                LabSkin.DrawRounded(r, 7f * K, new Color(0.05f, 0.06f, 0.09f, 0.94f));
                Write(new Rect(r.x + 10f * K, r.y, r.width - 20f * K, r.height), told, Bright);
            }
        }

        // ───────────────────────────── Timeline ─────────────────────────────

        static void Segment(float ax, float ay, float bx, float by) { GL.Vertex3(ax, ay, 0f); GL.Vertex3(bx, by, 0f); }

        void Lanes()
        {
            var all = Timeline;
            Fill(new Rect(Left, all.y, Screen.width - Inspector - Left, all.height), Back);
            Fill(new Rect(Left, all.y, Screen.width - Inspector - Left, 1f), Raised);
            float names = Mathf.Round(Mathf.Min(150f * K, all.width * 0.24f));
            var plot = new Rect(all.x + names, all.y + 6f * K, all.width - names - 4f * K, all.height - 8f * K);
            float ruler = 16f * K, events = 16f * K, matches = 10f * K;
            var graphs = new Rect(plot.x, plot.y + ruler + events + matches, plot.width, plot.height - ruler - events - matches);
            var r = session.Recorder;
            var e = Event.current;
            float Across(float tick) => plot.x + (tick - viewFrom) / Mathf.Max(1f, viewTo - viewFrom) * plot.width;
            float TickAt(float px) => viewFrom + (px - plot.x) / plot.width * (viewTo - viewFrom);

            // ─── the mouse: drag the playhead, wheel to zoom, right drag to slide
            if (e.type == EventType.MouseDown && plot.Contains(e.mousePosition))
            {
                if (e.button == 0) { scrub = 1f; direction = 0; Seek(Mathf.RoundToInt(TickAt(e.mousePosition.x))); GUIUtility.keyboardControl = 0; }
                else panFrom = TickAt(e.mousePosition.x);
                e.Use();
            }
            if (e.type == EventType.MouseDrag && scrub >= 0f) { Seek(Mathf.RoundToInt(TickAt(e.mousePosition.x))); e.Use(); }
            if (e.type == EventType.MouseDrag && !float.IsNaN(panFrom)) { float by = panFrom - TickAt(e.mousePosition.x); viewFrom += by; viewTo += by; follow = false; Clamp(); e.Use(); }
            if (e.rawType == EventType.MouseUp) { scrub = -1f; panFrom = float.NaN; follow = true; }
            if (e.type == EventType.ScrollWheel && all.Contains(e.mousePosition))
            {
                float at = TickAt(Mathf.Max(plot.x, e.mousePosition.x)), by = Mathf.Pow(1.12f, Mathf.Sign(e.delta.y));
                viewFrom = at - (at - viewFrom) * by; viewTo = at + (viewTo - at) * by;
                Clamp(); e.Use();
            }

            Write(new Rect(all.x + 6f * K, plot.y, names, ruler), "ticks " + (int)viewFrom + " to " + (int)viewTo, Faint);
            Write(new Rect(all.x + 6f * K, plot.y + ruler, names, events), "events", Faint);
            Write(new Rect(all.x + 6f * K, plot.y + ruler + events - 2f * K, names, matches + 4f * K), "matches", Faint);
            int from = Mathf.Max(track.First, Mathf.FloorToInt(viewFrom)), to = Mathf.Min(track.Last, Mathf.CeilToInt(viewTo));
            // seconds on the ruler
            float span = (viewTo - viewFrom) / Market.Rate, each = 1f;
            foreach (var s in new[] { 1f, 2f, 5f, 10f, 20f, 30f, 60f, 120f }) { each = s; if (span / s <= plot.width / (60f * K)) break; }
            for (float s = Mathf.Ceil(viewFrom / Market.Rate / each) * each; s * Market.Rate <= viewTo; s += each)
            {
                float px = Across(s * Market.Rate);
                Fill(new Rect(px, plot.y + 3f * K, 1f, plot.height), new Color(1f, 1f, 1f, 0.05f));
                if (px < plot.xMax - 34f * K) Write(new Rect(px + 3f * K, plot.y, 40f * K, ruler), s.ToString("0") + " s", Faint);
            }

            // ─── one lane for each chosen field
            int n = Mathf.Max(1, lanes.Count);
            float tall = graphs.height / n;
            for (int i = 0; i < lanes.Count; i++)
            {
                int c = lanes[i];
                var lane = new Rect(graphs.x, graphs.y + i * tall + 2f * K, graphs.width, tall - 3f * K);
                Fill(lane, new Color(1f, 1f, 1f, 0.028f));
                float low = float.MaxValue, high = float.MinValue;
                for (int t = from; t <= to; t++) { float v = track.Value(c, t); low = Mathf.Min(low, v); high = Mathf.Max(high, v); }
                if (high - low < 1f) { float mid = (high + low) / 2f; low = mid - 0.5f; high = mid + 0.5f; }
                var label = new Rect(all.x + 6f * K, lane.y, names - 24f * K, lane.height);
                bool two = lane.height > 30f * K;
                Write(new Rect(label.x, label.y, label.width, two ? label.height / 2f : label.height), r.Title(c), LaneColours[i]);
                if (two) Write(new Rect(label.x, label.center.y, label.width, label.height / 2f), Value(c, track.Value(c, session.Now)), Bright, bold);
                if (Button(new Rect(plot.x - 18f * K, lane.center.y - 8f * K, 14f * K, 16f * K), "x")) { lanes.RemoveAt(i); break; }
                if (e.type != EventType.Repaint || to <= from) continue;
                var mat = ShapeBatch.OverlayMaterial;
                if (mat == null) continue;
                mat.SetPass(0);
                GL.Begin(GL.LINES);
                if (session.Ghost != null) Curve(ghost, c, lane, low, high, new Color(0.76f, 0.58f, 1f, 0.55f), Across);
                Curve(track, c, lane, low, high, LaneColours[i], Across);
                GL.End();
                Write(new Rect(lane.x, lane.y, lane.width - 3f * K, 12f * K), high.ToString("0.#"), new Color(1f, 1f, 1f, 0.35f), right);
                if (lane.height > 30f * K) Write(new Rect(lane.x, lane.yMax - 12f * K, lane.width - 3f * K, 12f * K), low.ToString("0.#"), new Color(1f, 1f, 1f, 0.35f), right);
            }
            if (lanes.Count == 0) Write(graphs, "Click a field in the inspector to draw it here", Faint, centre);

            // ─── events, matches, the branch and the playhead
            if (e.type == EventType.Repaint)
            {
                float y = plot.y + ruler;
                var mat = ShapeBatch.OverlayMaterial;
                if (mat != null)
                {
                    // hundreds of marks, in one go
                    mat.SetPass(0);
                    GL.Begin(GL.QUADS);
                    void Mark(float px, float py, float w, float h, Color c) { GL.Color(c); GL.Vertex3(px, py, 0f); GL.Vertex3(px + w, py, 0f); GL.Vertex3(px + w, py + h, 0f); GL.Vertex3(px, py + h, 0f); }
                    for (int t = from; t <= to; t++)
                        foreach (var h in track[t].Events)
                        {
                            string name = r.Events[h.Kind];
                            float px = Across(t);
                            if (px < plot.x || px > plot.xMax) continue;
                            if (name == "sale") Mark(px, y + events * 0.55f, 1.5f * K, events * 0.3f, new Color(0.5f, 0.86f, 0.56f, 0.8f));
                            else if (name == "steal") Mark(px - 1f, y + 2f * K, 3f * K, events - 4f * K, Bad);
                            else if (name == "caught") Mark(px - 1f, y + 2f * K, 3f * K, events - 4f * K, Accent);
                            else if (name == "order") Mark(px, y + 2f * K, 2f * K, events * 0.4f, Bright);
                        }
                    GL.End();
                }
                if (search != null)
                    for (int i = 0; i < search.Matches.Count; i++)
                    {
                        float px = Across(search.Matches[i].Tick);
                        if (px >= plot.x && px <= plot.xMax) LabSkin.DrawRounded(new Rect(px - 3f * K, plot.y + ruler + events + 1f, 7f * K, 7f * K), 2f * K, i == matchAt ? Bright : Amber);
                    }
                if (session.BranchedAt >= viewFrom && session.BranchedAt <= viewTo)
                {
                    float px = Across(session.BranchedAt);
                    Fill(new Rect(px, plot.y, 2f * K, plot.height), Violet);
                    Write(new Rect(px + 4f * K, plot.y + ruler, 60f * K, events), "branch", Violet);
                }
                if (session.Now >= viewFrom - 0.5f && session.Now <= viewTo + 0.5f)
                {
                    float px = Mathf.Clamp(Across(session.Now), plot.x, plot.xMax - 1f);
                    Fill(new Rect(px, plot.y, Mathf.Max(1f, 1.5f * K), plot.height), Bright);
                    LabSkin.DrawRounded(new Rect(px - 5f * K, plot.y - 4f * K, 11f * K, 9f * K), 3f * K, Bright);
                }
            }
        }

        /// <summary> A step graph: for every column of pixels, from the least to the most of its ticks </summary>
        void Curve(Track of, int c, Rect lane, float low, float high, Color colour, Func<float, float> across)
        {
            GL.Color(colour);
            int from = Mathf.Max(of.First, Mathf.FloorToInt(viewFrom)), to = Mathf.Min(of.Last, Mathf.CeilToInt(viewTo));
            float Up(float v) => Mathf.Round(lane.yMax - 2f - Mathf.Clamp01((v - low) / (high - low)) * (lane.height - 4f)) + 0.5f;
            float column = -1f, least = 0f, most = 0f, last = 0f, x = 0f;
            for (int t = from; t <= to; t++)
            {
                float v = of.Value(c, t), px = Mathf.Floor(Mathf.Clamp(across(t), lane.x, lane.xMax)) + 0.5f;
                if (px != column)
                {
                    if (column >= 0f)
                    {
                        if (most > least) Segment(column, Up(least), column, Up(most));
                        Segment(column, Up(last), px, Up(last));
                        Segment(px, Up(last), px, Up(v));
                    }
                    column = px; least = most = v;
                }
                else { least = Mathf.Min(least, v); most = Mathf.Max(most, v); }
                last = v;
            }
            if (column >= 0f && most > least) Segment(column, Up(least), column, Up(most));
        }
    }
}
