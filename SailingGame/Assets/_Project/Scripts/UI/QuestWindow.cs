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
        const float Wide = 1180f, High = 900f, Side = 350f;
        /// <summary>So many rows fit on the left.</summary>
        const int Rows = 10;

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

        CareerState career;
        readonly UiBlocks ui = new UiBlocks();
        VisualElement root, left, right;
        Vector2Int builtFor;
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
            ui.Clear();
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

            PadNav.Layer(PadNav.QuestLayer);
            var act = ui.Tick(!PadInput.UsingPad, true);
            if (act == null) return;
            act();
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
            awaited.Clear();
            pilotWanted = false;
            var panel = ui.Begin(root, Mathf.Min(Screen.height / 1080f, Screen.width / 1300f), Wide, High);
            root.Show(true);
            ui.Part(panel, 0f, 0f, Side, High, UiTheme.ReadingSide);
            left = ui.Part(panel, 18f, 16f, Side - 36f, High - 32f);
            right = ui.Part(panel, Side + 28f, 18f, Wide - Side - 56f, High - 108f);
            var foot = ui.Part(panel, Side + 28f, High - 72f, Wide - Side - 56f, 52f, across: true);
            ui.Line(left, "Справи", 32, UiTheme.Text, true);
            List();
            if (chosen is QuestState s) Show(s, foot);
            else if (chosen is CareerQuests.Offer o) Show(o);
            else ui.Line(right, "Справ ще немає. Доручення дають у портах.", 21, UiTheme.Muted);
            if (asking) return;   // the answer first
            ui.Gap(foot);
            ui.Button(foot, "Закрити  (Esc)", Close, 200f, centred: true);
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
                    ui.Line(left, "Питаємо в порту…", 19, UiTheme.Muted);
                }
                else
                {
                    int had = rows;
                    if (task.Status == TaskStatus.RanToCompletion)
                        foreach (var o in task.Result) if (CareerQuests.Fresh(career, o)) Row(o, o.quest.def.title, "Можна взяти", UiTheme.Success);
                    if (rows == had) ui.Line(left, "Зараз немає", 19, UiTheme.Muted);
                }
            }
            var under = career.quests.FindAll(s => !s.over);
            under.Sort((a, b) => a.number - b.number);
            var asks = under.FindAll(CareerQuests.Asks);
            under.RemoveAll(asks.Contains);
            if (asks.Count + under.Count > 0) Head($"У роботі  ·  {asks.Count + under.Count}");
            foreach (var s in asks) Row(s, s.def.title, "! Потрібне рішення", UiTheme.Accent);
            foreach (var s in under) Row(s, s.def.title, "Триває", UiTheme.Muted);
            var over = career.quests.FindAll(s => s.over);
            over.Sort((a, b) => b.since.CompareTo(a.since));
            if (over.Count > 0 && rows < Rows) Head($"Завершені  ·  {over.Count}");
            foreach (var s in over) Row(s, s.def.title, $"День {Day(s.since)}{(Paid(s) > 0 ? $"  ·  {Paid(s):N0} песо" : "")}", UiTheme.Muted);

            void Head(string text) => ui.Line(left, text, 17, UiTheme.Muted, false, rows > 0 ? 18f : 10f);

            void Row(object of, string title, string state, Color color)
            {
                chosen ??= of;
                if (rows++ >= Rows) return;
                var b = ui.Button(left, title, () => Look(of), gap: 6f, edge: chosen == of ? UiTheme.MenuSelectionEdge : (Color?)null, down: 6f);
                ui.Line(b, state, 16, color);
            }
        }

        void Show(CareerQuests.Offer o)
        {
            var def = o.quest.def;
            ui.Line(right, def.title, 28, UiTheme.Text, true);
            var b = Inside(ui.Block(right, "Доручення", UiTheme.Text));
            ui.Line(b, def.text, 21, UiTheme.Text);
            foreach (var k in def.stakes)
                if (k.kind == Quest.Cargo) ui.Line(b, $"Вантаж: {CareerGoods.Names[k.good]}, {k.amount} т. У трюмі вільно {CareerHold.Free(career.ActiveShip)} т", 19, UiTheme.Muted, false, 8f);
            ui.Button(b, "Узяти справу", () => Take(o), gap: 14f, color: UiTheme.Accent, edge: UiTheme.MenuSelectionEdge, centred: true);
            Places(o, def, o.parts);
        }

        void Show(QuestState s, VisualElement foot)
        {
            var def = s.def;
            ui.Line(right, def.title, 28, UiTheme.Text, true);
            if (s.over)
            {
                var end = Inside(ui.Block(right, "Підсумок", UiTheme.Text, $"завершено, день {Day(s.since)}"));
                foreach (string id in s.outcomes)
                    if (Array.Find(def.outcomes, o => o.id == id) is { text: { Length: > 0 } text }) ui.Line(end, text, 21, UiTheme.Text);
                if (Paid(s) > 0) ui.Line(end, $"Отримано {Paid(s):N0} песо", 21, UiTheme.Success, true, 6f);
                Tally(s);
                return;
            }
            string now = Array.Find(def.situations, x => x.id == s.at)?.text ?? (s.at == Quest.End ? "Лишилося дочекатися того, що в дорозі." : "");
            bool asks = CareerQuests.Asks(s);
            var b = Inside(ui.Block(right, asks ? "Твоє рішення" : "Зараз", asks ? UiTheme.Accent : UiTheme.Text, edge: asks ? UiTheme.MenuSelectionEdge : (Color?)null));
            ui.Line(b, now, 21, UiTheme.Text);
            if (asks)
                foreach (var option in QuestRunner.Options(s))
                {
                    int over = CareerQuests.TooMuch(career, s, option);
                    ui.Button(b, option.text, over > 0 ? (Action)null : () => Choose(s, option), gap: 8f);
                    if (over > 0) ui.Line(b, $"! Не вистачає місця в трюмі: {over} т", 17, UiTheme.Warning, false, 2f);
                }
            Tally(s);
            Places(s, def, s.parts);
            if (!CareerQuests.CanQuit(s)) return;
            if (!asking) { ui.Button(foot, "Відмовитися від справи", () => asking = true, 270f, color: UiTheme.Muted, centred: true); return; }
            ui.Line(foot, "! Повернутися до неї не можна буде", 19, UiTheme.Warning);
            ui.Gap(foot);
            ui.Button(foot, "Ні, продовжити", () => asking = false, 180f, centred: true);
            ui.Button(foot, "Так, відмовитися", () => Quit(s), 190f, color: UiTheme.Danger, centred: true, left: 10f);
        }

        VisualElement Inside(VisualElement block)
        {
            var e = ui.Flow(block);
            ui.Pad(e, 18f, 12f);
            return e;
        }

        static int Paid(QuestState s)
        {
            int paid = 0;
            foreach (string e in s.effects)
                if (e.StartsWith("pay ", StringComparison.Ordinal)) paid += int.Parse(e.Substring(4), System.Globalization.CultureInfo.InvariantCulture);
            return paid;
        }

        /// <summary>What is at stake and where it is now.</summary>
        void Tally(QuestState s)
        {
            VisualElement block = null;
            foreach (var k in s.def.stakes)
                foreach (string t in k.told)
                {
                    int gap = t.IndexOf(' '), n = gap > 0 ? s.Count(k.id, t.Substring(0, gap)) : 0;
                    if (n == 0) continue;
                    bool first = block == null;
                    block ??= ui.Block(right, "Рахунок", UiTheme.Text);
                    var r = ui.Row(block, 38f, !first);
                    ui.Line(r, k.name, 20, UiTheme.Text);
                    ui.Gap(r);
                    string many = k.kind == Quest.Cargo ? $", {n} т" : k.amount > 1 ? $", {n}" : "";
                    ui.Line(r, t.Substring(gap + 1) + many, 20, t.StartsWith("lost ", StringComparison.Ordinal) ? UiTheme.Danger : UiTheme.Text);
                }
        }

        /// <summary>The places the player knows of and the ways to them from where she is now. Two of one name stand by their own
        /// names, so the order gives nothing away.</summary>
        void Places(object of, QuestDef def, List<QuestPart> parts)
        {
            const float where = 270f, km = 110f, time = 120f, bad = 140f;
            string Role(QuestPart p) => Array.Find(def.roles, r => r.id == p.role)?.name ?? "";
            int First(QuestPart p) => parts.FindIndex(q => Role(q) == Role(p));
            var shown = parts.FindAll(p => p.index >= 0 && Role(p) != "");
            if (shown.Count == 0) return;
            shown.Sort((a, b) => First(a) != First(b) ? First(a) - First(b) : string.CompareOrdinal(a.name, b.name));
            if (!ways.TryGetValue(of, out var task))
            {
                pilot ??= CareerQuests.Pilot(career);
                if (pilot == null) pilotWanted = true;
                else ways[of] = task = pilot.From(career.x, career.z, shown);
            }
            if (task != null && !task.IsCompleted) awaited.Add(task);
            var block = ui.Block(right, "Місця", UiTheme.Text, "орієнтовний шлях від корабля");
            var head = ui.Row(block, 26f, false);
            ui.Cell(head, "", where, UiTheme.Muted, false, 16);
            ui.Cell(head, "Шлях", km, UiTheme.Muted, size: 16);
            ui.Cell(head, "Час", time, UiTheme.Muted, size: 16);
            ui.Cell(head, "Поганий вітер", bad, UiTheme.Muted, size: 16);
            foreach (var p in shown)
            {
                var way = task != null && task.Status == TaskStatus.RanToCompletion ? task.Result.Find(w => w.to == p) : null;
                double dx = p.x - career.x, dz = p.z - career.z;
                var r = ui.Row(block, 56f);
                var name = ui.Flow(r);
                name.style.width = ui.Scaled(where);
                ui.Line(name, Role(p), 16, UiTheme.Muted);
                if (p.name != "") ui.Line(name, p.name, 20, UiTheme.Text);
                if (dx * dx + dz * dz <= (double)p.reach * p.reach) Told("корабель тут");
                else if (task == null || !task.IsCompleted) Told("рахуємо шлях…");
                else if (way == null || !way.found) Told("шлях невідомий");
                else
                {
                    ui.Cell(r, $"{way.km:0} км", km, UiTheme.Text);
                    ui.Cell(r, Span(way.days), time, UiTheme.Text);
                    ui.Cell(r, Span(way.daysBad), bad, UiTheme.Text);
                }
                ui.Gap(r);
                if (CareerScreen.IsOpen) ui.Button(r, "На мапі", () => { Close(); CareerScreen.ShowPlace(p.x, p.z); }, 92f, size: 17, down: 4f, centred: true);
                if (way?.Warning is not { } warning) continue;
                var warn = ui.Flow(block);
                ui.Pad(warn, 18f, 0f);
                warn.style.paddingBottom = ui.Scaled(8f);
                ui.Line(warn, "! " + warning, 17, UiTheme.Warning);

                void Told(string how) => ui.Cell(r, how, km + time + bad, UiTheme.Muted);
            }
        }

        static string Span(float days) => days < 1f ? $"{Mathf.Max(1, Mathf.CeilToInt(days * 24f))} год" : $"{days:0.#} доби";
        static int Day(double time) => (int)Math.Floor(time) + 1;
    }
}
