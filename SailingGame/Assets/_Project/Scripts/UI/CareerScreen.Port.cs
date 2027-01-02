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
    /// <summary>The port she lies in, over the paper map (MECHANICS.md M22.22): her berth and the market, in blocks
    /// (<see cref="UiBlocks"/>, #416). Made anew when something has changed.</summary>
    public sealed partial class CareerScreen
    {
        const float PortWide = 1180f, PortHigh = 900f, GoodH = 39f, NameW = 250f, PriceW = 150f, StockW = 150f, HoldW = 190f;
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

        VisualElement portRoot;
        readonly UiBlocks portBlocks = new UiBlocks();
        /// <summary>The offers were still being looked for when the screen was made.</summary>
        bool portWaits;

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
            ShowPort();
            map.Save();
            if (fromSea) ToIsland();
            fromSea = false;
        }

        void BuildPort()
        {
            portRoot = Ui.Box(root, UiTheme.ModalShade);
            ShowPort();
            RefreshPort();
        }

        void ShowPort() => portRoot?.Show(PortUp);

        /// <summary>After the map's own buttons, every frame.</summary>
        void TickPort(bool byMouse, bool byPad)
        {
            ShowPort();
            if (!PortUp) return;
            if (portWaits && CareerQuests.Offers(CareerSaves.Current, port).IsCompleted) RefreshPort();
            var act = portBlocks.Tick(byMouse, byPad);
            if (act == null) return;
            act();
            RefreshPort();
        }

        /// <summary>The screen made anew: her berth on top, then the goods by what is done with them here.</summary>
        void RefreshPort()
        {
            if (!portOpen || portRoot == null) return;
            var c = CareerSaves.Current;
            var ship = c.ActiveShip;
            var p = c.world.ports[port];
            var ui = portBlocks;
            var panel = ui.Begin(portRoot, u, PortWide, PortHigh);

            var name = ui.Part(panel, 28f, 14f, 760f, 76f);
            ui.Line(name, p.name, 32, UiTheme.Text, true);
            ui.Line(name, $"{PortSize(p)}  ·  {map.OwnerOf(p)}{(CareerMarket.Yard(p) ? "  ·  верф" : "")}{(CareerMarket.Store(p) ? "  ·  склад" : "")}", 18, UiTheme.Muted);
            var purse = ui.Part(panel, 800f, 14f, PortWide - 828f, 76f);
            ui.Line(purse, $"{c.money:N0} песо", 30, UiTheme.Accent, true).Anchor(TextAnchor.UpperRight);
            ui.Line(purse, $"День {c.Day}, {Mathf.FloorToInt((float)c.Hour):00}:{Mathf.FloorToInt((float)(c.Hour % 1.0) * 60f):00}", 18, UiTheme.Muted).Anchor(TextAnchor.UpperRight);

            var state = ui.Part(panel, 0f, 94f, PortWide, 62f, UiTheme.ReadingSide);
            int used = CareerHold.Used(ship), capacity = CareerHold.Capacity(ship.shipClass);
            float depth = CareerHold.SafeDepth(ship);
            State(28f, 560f, "Трюм", $"{used} / {capacity} т");
            State(660f, 220f, "Треба води", depth > 0f ? $"{depth:0.0} м" : "—");
            State(930f, 220f, "Хід", $"{CareerHold.Way(ship) * 100f:0} %");
            ui.Part(state, 28f, 48f, 560f, 6f, UiTheme.BlockHead);
            if (used > 0) ui.Part(state, 28f, 48f, 560f * used / capacity, 6f, UiTheme.Text);

            var body = ui.Part(panel, 28f, 158f, PortWide - 56f, PortHigh - 158f - 84f);
            var sells = ui.Block(body, "Порт продає", UiTheme.Text, "дешевше, ніж деінде");
            Heads(sells, "Є в порту", "Купити");
            var needs = ui.Block(body, "Порту потрібно", UiTheme.Success, "платить найдорожче");
            Heads(needs, "Ще візьме", "Продати");
            var rest = ui.Block(body, "Решта", UiTheme.Text, "візьме дешево й небагато");
            foreach (var pair in CareerGoods.Names)
            {
                var trade = CareerMarket.Of(c.world, port, pair.Key);
                Good(trade == PortTrade.Sells ? sells : trade == PortTrade.Needs ? needs : rest, pair.Key, pair.Value, trade);
            }

            var foot = ui.Part(panel, 28f, PortHigh - 72f, PortWide - 56f, 52f, across: true);
            var offers = CareerQuests.Offers(c, port);
            portWaits = !offers.IsCompleted;
            int n = offers.Status == TaskStatus.RanToCompletion ? Array.FindAll(offers.Result, o => CareerQuests.Fresh(c, o)).Length : 0;
            ui.Button(foot, portWaits ? "Питаємо про доручення…" : n > 0 ? $"Доручення порту: {n}  (J)" : "Доручень немає  (J)", () => QuestWindow.Open(), 320f,
                edge: n > 0 ? UiTheme.MenuSelectionEdge : (Color?)null, centred: true);
            ui.Gap(foot);
            ui.Button(foot, "Стояти добу", () => { c.time += 1.0; CareerQuests.Look(c); }, 200f, centred: true);
            ui.Button(foot, fromSea ? "У плавання  (Esc)" : "На мапу  (Esc)", ClosePort, 236f, centred: true, left: 12f);

            void State(float x, float wide, string what, string much)
            {
                var s = ui.Part(state, x, 10f, wide, 34f, across: true);
                ui.Line(s, what, 18, UiTheme.Muted);
                ui.Gap(s);
                ui.Line(s, much, 21, UiTheme.Text, true);
            }

            void Heads(VisualElement block, string much, string act)
            {
                var r = ui.Row(block, 26f, line: false);
                ui.Cell(r, "Товар", NameW, UiTheme.Muted, false, 16);
                ui.Cell(r, "Ціна за тонну", PriceW, UiTheme.Muted, size: 16);
                ui.Cell(r, much, StockW, UiTheme.Muted, size: 16);
                ui.Cell(r, "У трюмі", HoldW, UiTheme.Muted, size: 16);
                ui.Gap(r);
                ui.Line(r, act, 16, UiTheme.Muted);
            }

            void Good(VisualElement block, string good, string title, PortTrade trade)
            {
                bool sold = trade == PortTrade.Sells;
                int own = CareerHold.Count(ship, good), all = 0;
                foreach (var l in ship.hold) if (l.good == good) all += l.tons;
                bool canBuy = CareerMarket.CanBuy(c, port, good) > 0, canSell = CareerMarket.CanSell(c, port, good) > 0;
                var color = trade == PortTrade.Takes && all == 0 ? UiTheme.Muted : UiTheme.Text;
                var r = ui.Row(block, GoodH, lit: !sold && canSell);
                ui.Cell(r, char.ToUpper(title[0]) + title.Substring(1), NameW, color, false);
                ui.Cell(r, (sold ? CareerMarket.Asks(good) : CareerMarket.Pays(trade, good)).ToString("N0"), PriceW, trade == PortTrade.Needs ? UiTheme.Success : color);
                ui.Cell(r, $"{(sold ? CareerMarket.Stock(c, port, good) : CareerMarket.Room(c, port, good))} т", StockW, color);
                ui.Cell(r, all == 0 ? "—" : all == own ? $"{own} т" : $"{own} т, справи {all - own} т", HoldW, all == 0 ? UiTheme.Muted : UiTheme.Text);
                ui.Gap(r);
                // what was bought just now may go back, at a loss
                if (sold && canSell) Act($"Повернути по {CareerMarket.Pays(trade, good)}", true, 168f, () => CareerMarket.Sell(c, port, good, int.MaxValue));
                if (sold) { Act($"+{Lot}", canBuy, 74f, () => CareerMarket.Buy(c, port, good, Lot)); Act("Макс", canBuy, 74f, () => CareerMarket.Buy(c, port, good, int.MaxValue)); }
                else { Act($"−{Lot}", canSell, 74f, () => CareerMarket.Sell(c, port, good, Lot)); Act("Усе", canSell, 74f, () => CareerMarket.Sell(c, port, good, int.MaxValue)); }

                void Act(string text, bool can, float wide, Action act) => ui.Button(r, text, can ? act : null, wide, size: 18, down: 3f, centred: true, left: 8f);
            }
        }

        static string PortSize(Port p) => p.role switch { 3 => "Великий порт", 2 => "Середній порт", 1 => "Малий порт", _ => "Порт" };
    }
}
