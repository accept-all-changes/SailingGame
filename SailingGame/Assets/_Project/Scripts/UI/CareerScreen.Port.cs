using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailingGame.Career;
using SailingGame.Career.Quests;
using SailingGame.MapGen;
using SailingGame.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace SailingGame.UI
{
    /// <summary>The port she lies in, over the paper map (MECHANICS.md M22.22): her berth and the market. Made once with the map,
    /// the texts are set anew when something has changed.</summary>
    public sealed partial class CareerScreen
    {
        const float PortWide = 1180f, PortHigh = 900f, GoodH = 56f;
        /// <summary>Bought and sold by a press, t.</summary>
        const int Lot = 10;

        bool portOpen;
        int port = -1;
        /// <summary>The port called at from the sea, to be opened as the map is ready; −1: none. Closed, it leads back to sailing.</summary>
        int calling = -1;
        bool fromSea;

        /// <summary>From sailing up close into a port near by.</summary>
        internal static void CallAt(int port)
        {
            CareerVoyage.ToMap("");
            if (IsOpen) instance.calling = port;
        }
        VisualElement portBox, portShade;
        readonly List<(Label label, Func<(string text, Color color)> say)> portTexts = new List<(Label, Func<(string, Color)>)>();

        /// <summary>Nothing lies over the map.</summary>
        bool Clear => !menuOpen && !portOpen && !QuestWindow.IsOpen;
        bool PortUp => portOpen && !QuestWindow.IsOpen;

        void OpenPort()
        {
            fromSea = calling >= 0;
            port = fromSea ? calling : map.PortHere;
            calling = -1;
            if (port < 0) return;
            portOpen = true;
            RefreshPort();
        }

        void ClosePort()
        {
            if (!portOpen) return;
            portOpen = false;
            map.Save();
            if (fromSea) ToIsland();
            fromSea = false;
        }

        void RefreshPort()
        {
            if (!portOpen) return;
            foreach (var (label, say) in portTexts)
            {
                var (text, color) = say();
                label.Set(text, color);
            }
        }

        void BuildPort()
        {
            portTexts.Clear();
            portShade = Ui.Box(root, UiTheme.ModalShade);
            portShade.Place(0f, 0f, Screen.width, Screen.height);
            portBox = UiKit.Panel();
            portBox.style.position = Position.Absolute;
            root.Add(portBox);
            float x = (Screen.width / u - PortWide) * 0.5f, y = (Screen.height / u - PortHigh) * 0.5f;
            portBox.Place(Px(x, y, PortWide, PortHigh));
            CareerState C() => CareerSaves.Current;
            Port P() => C().world.ports[port];

            Text(28f, 20f, 700f, 34, () => (P().name, UiTheme.Text), true);
            Text(28f, 72f, 760f, 19, () => ($"{PortSize(P())}  ·  {map.OwnerOf(P())}{(CareerMarket.Yard(P()) ? "  ·  верф" : "")}{(CareerMarket.Store(P()) ? "  ·  склад" : "")}", UiTheme.Muted));
            Text(780f, 24f, 372f, 30, () => ($"{C().money:N0} песо", UiTheme.Accent), true, TextAnchor.UpperRight);
            Text(620f, 72f, 532f, 19, () =>
            {
                var ship = C().ActiveShip;
                float depth = CareerHold.SafeDepth(ship);
                return ($"Трюм {CareerHold.Used(ship)} / {CareerHold.Capacity(ship.shipClass)} т{(depth > 0f ? $"  ·  треба {depth:0.0} м води" : "")}  ·  хід {CareerHold.Way(ship) * 100f:0} %", UiTheme.Text);
            }, false, TextAnchor.UpperRight);

            const float hold = 190f, sells = 380f, buys = 790f, head = 120f;
            Head(28f, "Товар"); Head(hold, "У трюмі"); Head(sells, "Порт продає, за тонну"); Head(buys, "Порт купує, за тонну");
            float row = head + 34f;
            foreach (var pair in CareerGoods.Names)
            {
                string good = pair.Key, name = pair.Value;
                Text(28f, row + 12f, 160f, 21, () => (name, UiTheme.Text));
                Text(hold, row + 13f, 185f, 19, () =>
                {
                    int own = CareerHold.Count(C().ActiveShip, good), all = 0;
                    foreach (var l in C().ActiveShip.hold) if (l.good == good) all += l.tons;
                    return (all == 0 ? "—" : all == own ? $"{own} т" : $"{own} т, справи {all - own} т", all == 0 ? UiTheme.Muted : UiTheme.Text);
                });
                Text(sells, row + 13f, 205f, 19, () => CareerMarket.Of(C().world, port, good) != PortTrade.Sells ? ("—", UiTheme.Muted)
                    : ($"{CareerMarket.Asks(good)}  ·  є {CareerMarket.Stock(C(), port, good)} т", UiTheme.Text));
                Text(buys, row + 13f, 215f, 19, () =>
                {
                    var trade = CareerMarket.Of(C().world, port, good);
                    int room = CareerMarket.Room(C(), port, good);
                    if (trade == PortTrade.Sells && room == 0) return ("—", UiTheme.Muted);
                    return ($"{CareerMarket.Pays(trade, good)}  ·  {(trade == PortTrade.Needs ? "треба" : "візьме")} {room} т", trade == PortTrade.Needs ? UiTheme.Success : UiTheme.Text);
                });
                Trade(sells + 212f, $"+{Lot}", () => CareerMarket.CanBuy(C(), port, good) > 0, () => CareerMarket.Buy(C(), port, good, Lot));
                Trade(sells + 290f, "Макс", () => CareerMarket.CanBuy(C(), port, good) > 0, () => CareerMarket.Buy(C(), port, good, int.MaxValue));
                Trade(buys + 222f, $"−{Lot}", () => CareerMarket.CanSell(C(), port, good) > 0, () => CareerMarket.Sell(C(), port, good, Lot));
                Trade(buys + 300f, "Усе", () => CareerMarket.CanSell(C(), port, good) > 0, () => CareerMarket.Sell(C(), port, good, int.MaxValue));
                row += GoodH;

                void Trade(float at, string text, Func<bool> can, Action act)
                {
                    var b = Button(x + at, y + row, 72f, text, UiTheme.Text, () => { act(); RefreshPort(); });
                    b.shown = () => PortUp && can();
                }
            }

            var quests = Button(x + 28f, y + row + 10f, 340f, "", UiTheme.Text, () => QuestWindow.Open());
            quests.shown = () => PortUp;
            quests.text = () =>
            {
                var task = CareerQuests.Offers(C(), port);
                int n = 0;
                if (task.Status == TaskStatus.RanToCompletion) foreach (var o in task.Result) if (CareerQuests.Fresh(C(), o)) n++;
                return !task.IsCompleted ? "Питаємо про доручення…" : n > 0 ? $"Доручення порту: {n}  (J)" : "Доручень немає  (J)";
            };
            Text(28f, PortHigh - 62f, 420f, 19, () => ($"День {C().Day}, {Mathf.FloorToInt((float)C().Hour):00}:{Mathf.FloorToInt((float)(C().Hour % 1.0) * 60f):00}", UiTheme.Muted));
            Button(x + PortWide - 496f, y + PortHigh - 76f, 220f, "Стояти добу", UiTheme.Text, () =>
            {
                C().time += 1.0;
                CareerQuests.Look(C());
                RefreshPort();
            }).shown = () => PortUp;
            var leave = Button(x + PortWide - 264f, y + PortHigh - 76f, 236f, "", UiTheme.Text, ClosePort);
            leave.shown = () => PortUp;
            leave.text = () => fromSea ? "У плавання  (Esc)" : "На мапу  (Esc)";
            ShowPort();
            RefreshPort();

            void Head(float at, string text) => Text(at, head, 300f, 17, () => (text, UiTheme.Muted));

            void Text(float at, float top, float wide, int size, Func<(string, Color)> say, bool bold = false, TextAnchor anchor = TextAnchor.UpperLeft)
            {
                var l = Ui.Text(portBox, Mathf.RoundToInt(size * u), bold, anchor);
                l.style.unityFontDefinition = UiTheme.Font;
                l.enableRichText = false;
                l.Place(Px(at, top, wide, size * 1.5f));
                portTexts.Add((l, say));
            }
        }

        void ShowPort()
        {
            portShade.Show(PortUp);
            portBox.Show(PortUp);
        }

        static string PortSize(Port p) => p.role switch { 3 => "Великий порт", 2 => "Середній порт", 1 => "Малий порт", _ => "Порт" };
    }
}
