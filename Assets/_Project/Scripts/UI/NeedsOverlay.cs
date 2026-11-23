using System.Text;
using Simulation.Creatures;
using Simulation.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Simulation.UI
{
    /// <summary>
    /// Экран наблюдателя (для демонстрации комиссии): состояние жителя, ПОЧЕМУ он делает то, что делает
    /// (мотивы, рассмотренные варианты, вывод), его память и журнал событий, плюс время, погода,
    /// постройки и скорость симуляции. Клик ЛКМ по жителю выбирает его, Tab — следующий.
    /// Клавиши: H — скрыть экран, M — память/журнал, Пробел — пауза, 1–5 — скорость.
    /// </summary>
    public class NeedsOverlay : MonoBehaviour
    {
        public Creature selected;
        public bool showMemory;
        public bool hidden;

        static readonly string[] NeedNames = { "Сытость", "Вода", "Бодрость", "Здоровье", "Тепло", "Общение" };
        static readonly float[] Speeds = { 0f, 1f, 3f, 10f, 30f };

        GUIStyle box, title, text, small, wrap, label3d;
        Texture2D white;
        float scale = 1f;

        public static NeedsOverlay Instance { get; private set; }

        void Awake() => Instance = this;

        void Update()
        {
            if (selected == null) selected = FindFirstObjectByType<Creature>();
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && Camera.main != null && !OverUi(mouse.position.ReadValue()))
            {
                var ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out var hit, 500f))
                {
                    var c = hit.collider.GetComponentInParent<Creature>();
                    if (c != null) selected = c;
                }
            }

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.hKey.wasPressedThisFrame) hidden = !hidden;
            if (kb.mKey.wasPressedThisFrame) showMemory = !showMemory;
            if (kb.tabKey.wasPressedThisFrame) SelectNext();
            if (kb.spaceKey.wasPressedThisFrame) Time.timeScale = Time.timeScale > 0f ? 0f : 1f;
            if (kb.digit1Key.wasPressedThisFrame) Time.timeScale = Speeds[1];
            if (kb.digit2Key.wasPressedThisFrame) Time.timeScale = Speeds[2];
            if (kb.digit3Key.wasPressedThisFrame) Time.timeScale = Speeds[3];
            if (kb.digit4Key.wasPressedThisFrame) Time.timeScale = Speeds[4];
        }

        void SelectNext()
        {
            var all = FindObjectsByType<Creature>(FindObjectsSortMode.InstanceID);
            if (all.Length == 0) return;
            int i = System.Array.IndexOf(all, selected);
            selected = all[(i + 1) % all.Length];
        }

        bool OverUi(Vector2 mouse)
        {
            if (hidden) return false;
            float y = Screen.height - mouse.y;
            return mouse.x < 360 * scale || mouse.x > Screen.width - 460 * scale || y < 44 * scale;
        }

        void InitStyles()
        {
            scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2f);
            if (box != null && Mathf.Approximately(text.fontSize, Mathf.RoundToInt(14 * scale))) return;
            white = Texture2D.whiteTexture;
            var bg = new Texture2D(1, 1);
            bg.SetPixel(0, 0, new Color(0.06f, 0.07f, 0.09f, 0.72f));
            bg.Apply();
            box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 8, 8) };
            box.normal.background = bg;
            title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(17 * scale), fontStyle = FontStyle.Bold, richText = true };
            title.normal.textColor = new Color(1f, 0.86f, 0.55f);
            text = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(14 * scale), richText = true, wordWrap = true };
            text.normal.textColor = new Color(0.92f, 0.92f, 0.92f);
            wrap = new GUIStyle(text) { wordWrap = true };
            small = new GUIStyle(text) { fontSize = Mathf.RoundToInt(12 * scale) };
            label3d = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13 * scale), alignment = TextAnchor.MiddleCenter, richText = true };
            label3d.normal.textColor = Color.white;
        }

        void OnGUI()
        {
            InitStyles();
            DrawWorldLabels();
            if (hidden)
            {
                GUI.Label(new Rect(10, 10, 400, 30), "<b>H</b> — показать панель наблюдателя", text);
                return;
            }
            DrawTopBar();
            if (selected == null) return;
            DrawStatus(new Rect(10, 50 * scale, 340 * scale, Screen.height * 0.55f));
            DrawReasoning(new Rect(Screen.width - 450 * scale, 50 * scale, 440 * scale, Screen.height - 60 * scale));
            float logTop = 50 * scale + Screen.height * 0.55f + 8;
            var logRect = new Rect(10, logTop, Mathf.Min(Screen.width - 480 * scale, 640 * scale), Screen.height - logTop - 10);
            if (showMemory) DrawMemory(logRect); else DrawJournal(logRect);
        }

        // ---------- Верхняя панель ----------

        void DrawTopBar()
        {
            var env = selected != null ? selected.Environment : FindFirstObjectByType<SimEnvironment>();
            var r = new Rect(0, 0, Screen.width, 42 * scale);
            GUI.Box(r, GUIContent.none, box);
            GUILayout.BeginArea(new Rect(10, 6 * scale, Screen.width - 20, 34 * scale));
            GUILayout.BeginHorizontal();
            if (env != null && env.clock != null)
            {
                string tod = env.clock.IsNight ? "ночь" : env.clock.TimeOfDay < 0.35f ? "утро" : env.clock.TimeOfDay < 0.7f ? "день" : "вечер";
                GUILayout.Label($"<b>День {env.clock.Day + 1}, {Ru.Clock(env.clock.TimeOfDay)}</b> ({tod}){(env.IsRaining ? ", <color=#9cc8ff>дождь</color>" : "")}", text, GUILayout.Width(300 * scale));
                var sb = new StringBuilder("Постройки: ");
                bool any = false;
                for (int u = 1; u <= WorldTypes.UpgradeKindCount; u++)
                    if (env.IsBuilt((UpgradeKind)u)) { sb.Append(any ? ", " : "").Append(Ru.Upgrade((UpgradeKind)u)); any = true; }
                if (!any) sb.Append("пока ничего");
                GUILayout.Label(sb.ToString(), text, GUILayout.Width(Mathf.Max(200, Screen.width - 820 * scale)));
            }
            GUILayout.FlexibleSpace();
            GUILayout.Label("Скорость:", text, GUILayout.Width(80 * scale));
            for (int i = 0; i < Speeds.Length; i++)
            {
                string l = i == 0 ? "❚❚" : $"{Speeds[i]:0}×";
                bool on = Mathf.Approximately(Time.timeScale, Speeds[i]);
                if (GUILayout.Toggle(on, l, GUI.skin.button, GUILayout.Width(46 * scale), GUILayout.Height(26 * scale)) && !on) Time.timeScale = Speeds[i];
            }
            if (GUILayout.Button(showMemory ? "Журнал (M)" : "Память (M)", GUILayout.Width(110 * scale), GUILayout.Height(26 * scale))) showMemory = !showMemory;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ---------- Состояние ----------

        void DrawStatus(Rect r)
        {
            GUI.Box(r, GUIContent.none, box);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            var c = selected;
            GUILayout.Label($"{c.displayName}  <size={Mathf.RoundToInt(12 * scale)}><color=#aaa>{(c.IsAlive ? $"живёт {c.AgeDays:0.0} дн." : "погиб")}</color></size>", title);
            GUILayout.Label($"<color=#aaa>Мозг:</color> {c.Trace.brain}", small);
            GUILayout.Space(4);

            for (int i = 0; i < Needs.Count; i++)
            {
                var t = (NeedType)i;
                if (!c.Needs.IsEnabled(t)) continue;
                float v = c.Needs.Get(t);
                GUILayout.BeginHorizontal();
                GUILayout.Label(NeedNames[i], text, GUILayout.Width(90 * scale));
                var bar = GUILayoutUtility.GetRect(150 * scale, 16 * scale, GUILayout.Width(150 * scale));
                bar.y += 4 * scale;
                GUI.color = new Color(1f, 1f, 1f, 0.15f);
                GUI.DrawTexture(bar, white);
                GUI.color = v < 0.3f ? new Color(0.9f, 0.3f, 0.25f) : v < 0.6f ? new Color(0.95f, 0.75f, 0.25f) : new Color(0.4f, 0.8f, 0.4f);
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * v, bar.height), white);
                GUI.color = Color.white;
                GUILayout.Label($" {v:0.00}", text);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6);
            var state = new StringBuilder();
            if (c.IsSleeping) state.Append("спит; ");
            if (c.IsPoisoned) state.Append($"<color=#c9f>отравлен ({c.PoisonHours:0.0} ч)</color>; ");
            if (c.InHazard) state.Append("<color=#f88>в терновнике</color>; ");
            if (c.IsSheltered) state.Append("под крышей; ");
            if (c.NearFire) state.Append("у костра; ");
            GUILayout.Label($"<color=#aaa>Состояние:</color> {(state.Length == 0 ? "обычное" : state.ToString())}", text);

            var inv = new StringBuilder();
            for (int i = 1; i < WorldTypes.ItemTypeCount; i++)
            {
                int n = c.Inventory.Count((ItemType)i);
                if (n > 0) inv.Append(inv.Length > 0 ? ", " : "").Append($"{Ru.Item((ItemType)i)} ×{n}");
            }
            GUILayout.Label($"<color=#aaa>Сумка ({c.Inventory.Total}/{c.Inventory.capacity}):</color> {(inv.Length == 0 ? "пусто" : inv.ToString())}", text);
            GUILayout.Label($"<color=#aaa>Сейчас:</color> <b>{c.LastDecision}</b>", text);

            var e = c.Experience;
            GUILayout.Space(4);
            GUILayout.Label("<color=#aaa>Пережитый опыт (из него — решения о стройке):</color>", small);
            GUILayout.Label($"мёрз {e.coldHours:0.0} ч · мок {e.rainOutsideHours:0.0} ч · спал на земле {e.groundSleeps} · " +
                            $"колодец пуст {e.wellEmpty} · к реке {e.riverTrips} · костёр погас {e.fireFoundOut} · мест не было {e.shelterFull}", small);
            GUILayout.EndArea();
        }

        // ---------- Рассуждение ----------

        void DrawReasoning(Rect r)
        {
            GUI.Box(r, GUIContent.none, box);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            var tr = selected.Trace;
            GUILayout.Label("Почему он это делает", title);
            GUILayout.Label($"<color=#aaa>Решение принято в {tr.time}</color>", small);
            GUILayout.Space(4);

            GUILayout.Label("<b>Что его беспокоит</b>", text);
            if (tr.motives.Count == 0) GUILayout.Label("• ничего срочного", text);
            foreach (var m in tr.motives) GUILayout.Label($"• {m}", text);

            GUILayout.Space(6);
            GUILayout.Label("<b>Что он взвесил</b>", text);
            int shown = 0;
            foreach (var o in tr.options)
            {
                if (shown++ > 14) { GUILayout.Label("…", small); break; }
                if (o.chosen) GUILayout.Label($"<color=#8f8>✔ {o.text}</color>", text);
                else if (o.rejected) GUILayout.Label($"<color=#999>✘ {o.text}</color>", small);
                else GUILayout.Label($"  {o.text}", small);
            }

            GUILayout.Space(6);
            GUILayout.Label("<b>Вывод</b>", text);
            GUILayout.Label(tr.conclusion, wrap);
            if (!string.IsNullOrEmpty(tr.comparison)) GUILayout.Label($"<color=#aaa>{tr.comparison}</color>", small);
            GUILayout.EndArea();
        }

        // ---------- Журнал и память ----------

        void DrawJournal(Rect r)
        {
            GUI.Box(r, GUIContent.none, box);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            GUILayout.Label("Журнал событий", title);
            var entries = selected.Journal.Entries;
            int lines = Mathf.Max(3, Mathf.FloorToInt((r.height - 50 * scale) / (20 * scale)));
            for (int i = entries.Count - 1; i >= 0 && i >= entries.Count - lines; i--)
                GUILayout.Label(entries[i], small);
            GUILayout.EndArea();
        }

        void DrawMemory(Rect r)
        {
            GUI.Box(r, GUIContent.none, box);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            GUILayout.Label("Что он знает о мире", title);
            GUILayout.Label("<color=#aaa>Состояние объектов «по памяти» — каким он видел их в последний раз.</color>", small);
            var p = selected.Perception;
            int lines = Mathf.Max(3, Mathf.FloorToInt((r.height - 70 * scale) / (19 * scale)));
            int n = 0;
            foreach (var s in p.Slots)
            {
                if (n++ >= lines) break;
                var o = s.obj;
                var sb = new StringBuilder();
                sb.Append(s.visible ? "<color=#8f8>вижу</color>" : "<color=#bbb>помню</color>");
                sb.Append($"  {o.Label}, {s.distance:0} м: ");
                if (o.type == WorldObjectType.Campfire) sb.Append(s.burning ? "горит" : "погас");
                else if (o.Construction != null) sb.Append(o.Construction.Built ? "построено" : o.Construction.Unlocked ? $"строится, {s.normalized * 100:0}%" : "сначала нужно другое");
                else if (o.type == WorldObjectType.Thorns) sb.Append("колючие заросли — опасно идти");
                else if (o.infinite) sb.Append("всегда есть");
                else sb.Append(s.hasResource ? $"есть ({s.normalized * 100:0}%)" : "пусто");
                if (p.IsKnownToxic(o)) sb.Append(" — <color=#f88>ядовит</color>");
                else if (p.IsKnownSafe(o)) sb.Append(" — <color=#8f8>съедобен</color>");
                else if (o.type == WorldObjectType.WildBush) sb.Append(" — не знаю, съедобен ли");
                GUILayout.Label(sb.ToString(), small);
            }
            GUILayout.EndArea();
        }

        // ---------- Подписи над жителями ----------

        void DrawWorldLabels()
        {
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var c in FindObjectsByType<Creature>(FindObjectsSortMode.None))
            {
                var sp = cam.WorldToScreenPoint(c.transform.position + Vector3.up * 2.6f);
                if (sp.z < 0f) continue;
                string act = !c.IsAlive ? "✝" : c.IsSleeping ? "спит… z z" : c.LastDecision;
                bool sel = c == selected;
                string txt = sel ? $"<b><color=#ffd27a>{c.displayName}</color></b>\n{act}" : act;
                var size = label3d.CalcSize(new GUIContent(txt));
                var rect = new Rect(sp.x - size.x * 0.5f - 6, Screen.height - sp.y - size.y, size.x + 12, size.y + 4);
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(rect, white);
                GUI.color = Color.white;
                GUI.Label(rect, txt, label3d);
            }
        }
    }
}
