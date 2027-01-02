using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailingGame.Career;
using SailingGame.Career.Quests;
using SailingGame.Core;
using SailingGame.UI.Toolkit;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SailingGame.UI
{
    /// <summary>
    /// The career's quests (MECHANICS.md M22.23, #412): what the port offers, those under way, and those done, on the left; the
    /// one looked at on the right, with its choices, its tally and the ways to its places. One window for the paper map and for
    /// sailing up close: J, or by itself when a quest comes to a choice or to its end. The time stands while it is open.
    /// The elements are made anew when something has changed.
    /// </summary>
    public sealed class QuestWindow : MonoBehaviour
    {
        const float Wide = 1180f, High = 900f, Side = 350f, Top = 84f, Bottom = 90f;
        /// <summary>So many rows fit on the left.</summary>
        const int Rows = 11;

        static QuestWindow instance;
        static int closedAt = -1;
        public static bool IsOpen { get; private set; }
        /// <summary>Open, or closed in this very frame: the key and the click that closed it are nobody else's.</summary>
        public static bool Blocks => IsOpen || closedAt == Time.frameCount;

        /// <summary>So many quests wait for the player's choice.</summary>
        internal static int Asked
        {
            get
            {
                if (askedAt == Time.frameCount) return asked;
                askedAt = Time.frameCount;
                asked = CareerSaves.Current == null ? 0 : CareerSaves.Current.quests.FindAll(CareerQuests.Asks).Count;
                return asked;
            }
        }
        static int asked, askedAt = -1;

        sealed class Btn
        {
            public VisualElement box;
            public Action act;
            public bool lit;
        }

        CareerState career;
        VisualElement root, left, right;
        Vector2Int builtFor;
        float u;
        readonly List<Btn> buttons = new List<Btn>();
        Btn pressed;
        /// <summary>The one looked at: a <see cref="QuestState"/> or a <see cref="CareerQuests.Offer"/>.</summary>
        object chosen;
        bool asking, changed;
        QuestPilot pilot;
        bool pilotWanted;
        readonly Dictionary<object, Task<List<QuestPassage>>> ways = new Dictionary<object, Task<List<QuestPassage>>>();
        /// <summary>The window is made anew when one of these is done.</summary>
        readonly List<Task> awaited = new List<Task>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("Quest Window");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<QuestWindow>();
        }

        internal static void Open(QuestState show = null)
        {
            var w = instance;
            if (w == null || IsOpen || CareerSaves.Current == null) return;
            var layer = HudRoot.Layer(HudLayer.Popups);
            if (layer == null) return;
            w.root ??= Ui.Box(layer, UiTheme.ModalShade, "Quests");
            w.root.BringToFront();
            w.career = CareerSaves.Current;
            w.chosen = show;
            w.asking = w.changed = false;
            w.Reckon();
            IsOpen = true;
            GameTime.Hold(w);
            w.Build();
        }

        void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            closedAt = Time.frameCount;
            root.Show(false);
            buttons.Clear();
            ways.Clear();
            awaited.Clear();
            GameTime.Release(this);
            if (changed && CareerSaves.Current == career) CareerScreen.QuestsDone();
            career = null;
            chosen = null;
        }

        void OnDestroy()
        {
            Close();
            root?.RemoveFromHierarchy();
            if (instance == this) instance = null;
        }

        /// <summary>The ways anew: she is elsewhere, or sits otherwise in the water.</summary>
        void Reckon()
        {
            pilot = null;
            ways.Clear();
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            var kb = Keyboard.current;
            bool key = kb != null && kb.jKey.wasPressedThisFrame && !CheckList.Typing;
            if (IsOpen)
            {
                if (key || PadInput.Cancel() || CareerSaves.Current != career || !(CareerScreen.IsOpen || CareerVoyage.Active)) Close();
                return;
            }
            if (CareerSaves.Current == null) return;
            bool map = CareerScreen.QuestsFit;
            if (key && (map || CareerVoyage.QuestsFit(false))) Open();
            else if (map && CareerScreen.MapClear && PadInput.UsingPad && PadInput.Pad != null && PadInput.Take(PadInput.Pad.dpad.down)) Open();
            else if ((map || CareerVoyage.QuestsFit(true)) && CareerQuests.TakeNews(CareerSaves.Current) is { } news) Open(news);
        }

        void LateUpdate()
        {
            if (!IsOpen) return;
            if (pilotWanted) pilot = CareerQuests.Pilot(career);
            if (builtFor.x != Screen.width || builtFor.y != Screen.height || (pilotWanted && pilot != null) || awaited.Exists(t => t.IsCompleted)) Build();

            var mouse = Mouse.current;
            bool byMouse = mouse != null && !PadInput.UsingPad;
            Vector2 at = byMouse ? mouse.position.ReadValue() : default;
            at.y = Screen.height - at.y;
            PadNav.Layer(PadNav.QuestLayer);
            Btn fired = null;
            foreach (var b in buttons)
            {
                var r = b.box.worldBound;
                if (!(r.width > 0f)) continue;   // not laid out yet
                bool over = byMouse && r.Contains(at);
                if (PadNav.Element(r)) fired = b;
                bool focused = PadNav.LastFocused;
                if (over && mouse.leftButton.wasPressedThisFrame) pressed = b;
                if (over && mouse.leftButton.wasReleasedThisFrame && pressed == b) fired = b;
                b.box.Fill(UiTheme.ButtonFill(enabled: true, pressed: pressed == b, hovered: over || focused));
            }
            if (byMouse && mouse.leftButton.wasReleasedThisFrame) pressed = null;
            if (fired == null) return;
            fired.act();
            if (IsOpen) Build();
        }

        // ------------------------------------------------------------------ what the buttons do

        void Look(object at)
        {
            chosen = at;
            asking = false;
        }

        void Take(CareerQuests.Offer offer)
        {
            Look(CareerQuests.Begin(career, offer));
            changed = true;
        }

        void Choose(QuestState s, Quest.Step option)
        {
            if (!CareerQuests.Choose(career, s, option)) return;
            Happened();
        }

        void Quit(QuestState s)
        {
            CareerQuests.Quit(career, s);
            Happened();
        }

        void Happened()
        {
            asking = false;
            changed = true;
            CareerQuests.TakeNews(career);   // it is being looked at; any other has its mark on the left
            Reckon();
        }

        // ------------------------------------------------------------------ making it

        void Build()
        {
            builtFor = new Vector2Int(Screen.width, Screen.height);
            u = Mathf.Min(Screen.height / 1080f, Screen.width / 1300f);
            buttons.Clear();
            awaited.Clear();
            pressed = null;
            pilotWanted = false;
            root.Clear();
            root.Place(0f, 0f, Screen.width, Screen.height);
            root.Show(true);
            var panel = UiKit.Panel();
            panel.style.position = Position.Absolute;
            root.Add(panel);
            panel.Place(Mathf.Round((Screen.width - Wide * u) * 0.5f), Mathf.Round((Screen.height - High * u) * 0.5f), Mathf.Round(Wide * u), Mathf.Round(High * u));
            left = Column(28f, Top, Side);
            right = Column(28f + Side + 36f, Top, Wide - Side - 92f);
            var head = Column(28f, 20f, 700f);
            Line(head, "Справи", 34, UiTheme.Text, true);
            var foot = Column(Wide - 264f, High - 76f, 236f);
            List();
            if (chosen is QuestState s) Show(s);
            else if (chosen is CareerQuests.Offer o) Show(o);
            else Line(right, "Справ ще немає. Доручення дають у портах.", 21, UiTheme.Muted);
            Button(foot, "Закрити  (Esc)", Close, centred: true);

            VisualElement Column(float x, float y, float wide)
            {
                var c = Ui.Box(panel);
                c.Place(Mathf.Round(x * u), Mathf.Round(y * u), Mathf.Round(wide * u), Mathf.Round((y < High * 0.5f ? High - Bottom - y : 60f) * u));
                c.style.overflow = Overflow.Hidden;
                return c;
            }
        }

        /// <summary>The left side. With nothing chosen: what waits for a choice, or else the first.</summary>
        void List()
        {
            int port = CareerScreen.PortNow, rows = 0;
            chosen ??= career.quests.Find(CareerQuests.Asks);
            if (port >= 0)
            {
                Head("Доручення порту");
                var task = CareerQuests.Offers(career, port);
                if (!task.IsCompleted)
                {
                    awaited.Add(task);
                    Line(left, "Питаємо в порту…", 19, UiTheme.Muted);
                }
                else
                {
                    int had = rows;
                    if (task.Status == TaskStatus.RanToCompletion)
                        foreach (var o in task.Result) if (CareerQuests.Fresh(career, o)) Row(o, o.quest.def.title, "", UiTheme.Text);
                    if (rows == had) Line(left, "Зараз немає", 19, UiTheme.Muted);
                }
            }
            var under = career.quests.FindAll(s => !s.over);
            under.Sort((a, b) => a.number - b.number);
            var asks = under.FindAll(CareerQuests.Asks);
            under.RemoveAll(asks.Contains);
            if (asks.Count + under.Count > 0) Head("У роботі");
            foreach (var s in asks) Row(s, s.def.title, "! Потрібне рішення", UiTheme.Accent);
            foreach (var s in under) Row(s, s.def.title, "", UiTheme.Text);
            var over = career.quests.FindAll(s => s.over);
            over.Sort((a, b) => b.since.CompareTo(a.since));
            if (over.Count > 0 && rows < Rows) Head("Завершені");
            foreach (var s in over) Row(s, s.def.title, $"День {Day(s.since)}", UiTheme.Muted);

            void Head(string text) => Line(left, text, 17, UiTheme.Muted, false, rows > 0 ? 18f : 4f);

            void Row(object of, string title, string under2, Color color)
            {
                if (chosen == null) chosen = of;
                if (rows++ >= Rows) return;
                var b = Button(left, title, () => Look(of));
                b.lit = chosen == of;
                b.box.Frame(UiTheme.BorderWidth, b.lit ? UiTheme.MenuSelectionEdge : Color.clear);
                if (under2 != "") Line(b.box, under2, 16, color);
            }
        }

        void Show(CareerQuests.Offer o)
        {
            var def = o.quest.def;
            Line(right, def.title, 28, UiTheme.Text, true);
            Line(right, def.text, 21, UiTheme.Text, false, 10f);
            foreach (var k in def.stakes)
                if (k.kind == Quest.Cargo) Line(right, $"Вантаж: {CareerGoods.Names[k.good]}, {k.amount} т. У трюмі вільно {CareerHold.Free(career.ActiveShip)} т", 19, UiTheme.Text, false, 10f);
            Places(o, def, o.parts);
            Button(right, "Узяти справу", () => Take(o), 22f, UiTheme.Accent);
        }

        void Show(QuestState s)
        {
            var def = s.def;
            Line(right, def.title, 28, UiTheme.Text, true);
            if (s.over)
            {
                Line(right, $"Завершено, день {Day(s.since)}", 19, UiTheme.Muted, false, 4f);
                foreach (string id in s.outcomes)
                    if (Array.Find(def.outcomes, o => o.id == id) is { text: { Length: > 0 } text }) Line(right, text, 21, UiTheme.Text, false, 10f);
                int paid = 0;
                foreach (string e in s.effects)
                    if (e.StartsWith("pay ", StringComparison.Ordinal)) paid += int.Parse(e.Substring(4), System.Globalization.CultureInfo.InvariantCulture);
                if (paid > 0) Line(right, $"Отримано {paid:N0} песо", 21, UiTheme.Success, false, 10f);
                Tally(s);
                return;
            }
            bool runs = CareerQuests.Asks(s);
            string now = Array.Find(def.situations, x => x.id == s.at)?.text ?? (s.at == Quest.End ? "Лишилося дочекатися того, що в дорозі." : "");
            Line(right, now, 21, UiTheme.Text, false, 10f);
            if (runs)
                foreach (var option in QuestRunner.Options(s))
                {
                    int over = CareerQuests.TooMuch(career, s, option);
                    if (over > 0) Line(right, $"{option.text}. Не вистачає місця в трюмі: {over} т", 19, UiTheme.Warning, false, 12f);
                    else Button(right, option.text, () => Choose(s, option), 10f);
                }
            Tally(s);
            Places(s, def, s.parts);
            if (!CareerQuests.CanQuit(s)) return;
            if (!asking) { Button(right, "Відмовитися від справи", () => asking = true, 22f); return; }
            Line(right, "Відмовитися? Повернутися до цієї справи не можна.", 19, UiTheme.Warning, false, 22f);
            Button(right, "Ні, продовжити", () => asking = false, 8f);
            Button(right, "Так, відмовитися", () => Quit(s), 8f, UiTheme.Danger);
        }

        /// <summary>What is at stake and where it is now.</summary>
        void Tally(QuestState s)
        {
            bool any = false;
            foreach (var k in s.def.stakes)
                foreach (string t in k.told)
                {
                    int gap = t.IndexOf(' '), n = gap > 0 ? s.Count(k.id, t.Substring(0, gap)) : 0;
                    if (n == 0) continue;
                    if (!any) Line(right, "Рахунок", 17, UiTheme.Muted, false, 20f);
                    any = true;
                    string many = k.kind == Quest.Cargo ? $", {n} т" : k.amount > 1 ? $", {n}" : "";
                    Line(right, $"{k.name}: {t.Substring(gap + 1)}{many}", 19, t.StartsWith("lost ", StringComparison.Ordinal) ? UiTheme.Danger : UiTheme.Text, false, 4f);
                }
        }

        /// <summary>The places the player knows of and the ways to them from where she is now. Two of one name stand by their own
        /// names, so the order gives nothing away.</summary>
        void Places(object of, QuestDef def, List<QuestPart> parts)
        {
            string Role(QuestPart p) => Array.Find(def.roles, r => r.id == p.role)?.name ?? "";
            var shown = parts.FindAll(p => p.index >= 0 && Role(p) != "");
            if (shown.Count == 0) return;
            shown.Sort((a, b) => Role(a) != Role(b) ? parts.IndexOf(parts.Find(p => Role(p) == Role(a))) - parts.IndexOf(parts.Find(p => Role(p) == Role(b)))
                : string.CompareOrdinal(a.name, b.name));
            if (!ways.TryGetValue(of, out var task))
            {
                pilot ??= CareerQuests.Pilot(career);
                if (pilot == null) pilotWanted = true;
                else ways[of] = task = pilot.From(career.x, career.z, shown);
            }
            if (task != null && !task.IsCompleted) awaited.Add(task);
            Line(right, "Місця й орієнтовний шлях від корабля", 17, UiTheme.Muted, false, 20f);
            foreach (var p in shown)
            {
                var way = task != null && task.Status == TaskStatus.RanToCompletion ? task.Result.Find(w => w.to == p) : null;
                double dx = p.x - career.x, dz = p.z - career.z;
                string name = p.name != "" ? $"{Role(p)}: {p.name}" : Role(p), how;
                if (dx * dx + dz * dz <= (double)p.reach * p.reach) how = "корабель тут";
                else if (task == null || !task.IsCompleted) how = "рахуємо шлях…";
                else if (way == null || !way.found) how = "шлях невідомий";
                else how = $"{way.km:0} км, близько {Span(way.days)}, за поганого вітру {Span(way.daysBad)}";
                Line(right, $"{name}  ·  {how}", 19, UiTheme.Text, false, 6f);
                if (way?.Warning is { } warning) Line(right, "! " + warning, 18, UiTheme.Warning, false, 2f);
            }
            if (!CareerScreen.IsOpen) return;
            var row = Ui.Row(right);
            row.style.position = Position.Relative;
            row.style.flexShrink = 0f;
            row.style.flexWrap = Wrap.Wrap;
            foreach (var p in shown)
            {
                var b = Button(row, "На мапі: " + (p.name != "" ? p.name : Role(p)), () => { Close(); CareerScreen.ShowPlace(p.x, p.z); }, 8f, size: 17);
                b.box.style.marginRight = 8f * u;
            }
        }

        static string Span(float days) => days < 1f ? $"{Mathf.Max(1, Mathf.CeilToInt(days * 24f))} год" : $"{days:0.#} доби";
        static int Day(double time) => (int)Math.Floor(time) + 1;

        // ------------------------------------------------------------------ its parts

        Label Line(VisualElement to, string text, int size, Color color, bool bold = false, float gap = 0f)
        {
            var l = Ui.Text(to, Mathf.RoundToInt(size * u), bold).InRow();
            l.style.unityFontDefinition = UiTheme.Font;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginTop = gap * u;
            l.style.flexShrink = 0f;
            l.enableRichText = false;
            l.Set(text, color);
            return l;
        }

        Btn Button(VisualElement to, string text, Action act, float gap = 6f, Color? color = null, bool centred = false, int size = 20)
        {
            var b = new Btn { act = act, box = new VisualElement { pickingMode = PickingMode.Ignore } };
            var s = b.box.style;
            s.flexShrink = 0f;
            s.marginTop = gap * u;
            s.paddingLeft = s.paddingRight = 14f * u;
            s.paddingTop = s.paddingBottom = 9f * u;
            to.Add(b.box);
            var l = Line(b.box, text, size, color ?? UiTheme.Text);
            if (centred) l.Anchor(TextAnchor.MiddleCenter);
            buttons.Add(b);
            return b;
        }
    }
}
