using System;
using System.Collections.Generic;
using SailingGame.MapGen;

namespace SailingGame.Career
{
    /// <summary>What a port does with a good: sells its own cheaply, needs it and pays well, or takes it for little.</summary>
    public enum PortTrade { Sells, Needs, Takes }

    /// <summary>How much of a good has been bought from a port, or sold to it, and when that was so: it is made good with time.</summary>
    [Serializable]
    public sealed class MarketCount
    {
        /// <summary>Index in <see cref="WorldData.ports"/>.</summary>
        public int port;
        public string good = "";
        public float tons;
        public double time;
    }

    /// <summary>
    /// Trade in the ports (MECHANICS.md M22.22). What a port sells and needs comes of whose it is, where it stands and how large it
    /// is, the same for the same world. Prices stand still, the quantity does not: a port runs out, and has it again in
    /// <see cref="RefillDays"/>, so that one way cannot be sailed for ever (the user, 2027-01-02).
    /// </summary>
    public static class CareerMarket
    {
        const float RefillDays = 10f;
        /// <summary>Of a good's price: what a port asks for its own, pays for what it needs, and for anything else.</summary>
        const float Own = 0.75f, Needed = 1.3f, Any = 0.7f;
        /// <summary>Of what a port would take if it needed it.</summary>
        const float AnyShare = 0.25f;

        /// <summary>Pesos a ton, and the tons a great port has or needs. The dear goods are few: a hold of timber and a few tons of
        /// silver earn about as much, by another purse and another draught.</summary>
        static readonly Dictionary<string, (int price, int tons)> Goods = new Dictionary<string, (int, int)>
        {
            ["timber"] = (10, 400), ["food"] = (14, 300), ["iron"] = (20, 220), ["canvas"] = (40, 100), ["rigging"] = (45, 90),
            ["shot"] = (50, 80), ["sugar"] = (60, 70), ["tobacco"] = (90, 45), ["copper"] = (120, 30), ["silver"] = (600, 4),
        };

        /// <summary>What ports of a kind may sell and need; each has some of it.</summary>
        static (string sells, string needs) Kind(Port port) => port.place switch
        {
            PortPlace.City => ("canvas rigging shot sugar iron", "food timber copper tobacco silver"),
            PortPlace.Mine => ("silver copper", "food timber shot iron"),
            PortPlace.Delta => ("timber food sugar", "canvas iron shot"),
            _ => port.faction switch
            {
                Faction.FirstEmpire or Faction.SecondEmpire => ("canvas rigging shot iron food", "timber sugar tobacco copper silver"),
                Faction.NewWorld => ("sugar tobacco timber food", "shot canvas iron rigging silver"),
                Faction.Company => ("copper sugar tobacco iron canvas", "food timber rigging shot silver"),
                Faction.FreeHavens => ("food timber tobacco sugar copper", "canvas iron shot rigging"),
                _ => ("food timber tobacco", "iron canvas shot"),
            },
        };

        /// <summary>Great ports build and mend ships; the gold mine's only loads them.</summary>
        public static bool Yard(Port port) => port.role == 3 && port.place != PortPlace.Mine;
        public static bool Store(Port port) => port.role >= 2;

        public static PortTrade Of(WorldData world, int port, string good)
        {
            var p = world.ports[port];
            var (sells, needs) = Kind(p);
            int n = p.role == 3 ? 4 : p.role == 1 ? 2 : 3;
            return Picked(sells, 1) ? PortTrade.Sells : Picked(needs, 2) ? PortTrade.Needs : PortTrade.Takes;

            // the n of them that stand first when shuffled by the world and the port
            bool Picked(string pool, uint salt)
            {
                var all = pool.Split(' ');
                if (Array.IndexOf(all, good) < 0) return false;
                uint mine = Roll(good, salt);
                int before = 0;
                foreach (string g in all) if (g != good && Roll(g, salt) < mine) before++;
                return before < n;
            }

            uint Roll(string g, uint salt)
            {
                uint h = (uint)world.seed * 2654435761u ^ (uint)port * 40503u ^ salt * 0x9E3779B9u;
                foreach (char c in g) h = (h ^ c) * 16777619u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                return h;
            }
        }

        /// <summary>Asked of the player for a ton, pesos.</summary>
        public static int Asks(string good) => (int)Math.Ceiling(Goods[good].price * (double)Own - 1e-4);

        /// <summary>Paid to the player for a ton, pesos.</summary>
        public static int Pays(PortTrade trade, string good) => (int)Math.Floor(Goods[good].price * (double)(trade == PortTrade.Needs ? Needed : Any) + 1e-4);

        static int Most(WorldData world, int port, string good) =>
            Math.Max(1, (int)Math.Round(Goods[good].tons * (world.ports[port].role switch { 3 => 1f, 1 => 0.3f, _ => 0.6f })
                * (Of(world, port, good) == PortTrade.Takes ? AnyShare : 1f)));

        /// <summary>Gone from the port's stock, or brought to it, and not yet made good, t.</summary>
        static float Used(CareerState c, int port, string good)
        {
            var m = c.market.Find(k => k.port == port && k.good == good);
            return m == null ? 0f : Math.Max(0f, m.tons - Most(c.world, port, good) * (float)((c.time - m.time) / RefillDays));
        }

        /// <summary>The port has so much to sell, t; 0: it does not sell that.</summary>
        public static int Stock(CareerState c, int port, string good) => Of(c.world, port, good) != PortTrade.Sells ? 0
            : Math.Max(0, (int)Math.Floor(Most(c.world, port, good) - Used(c, port, good) + 1e-3f));

        /// <summary>The port would take so much more, t. Of its own goods only what it has just sold.</summary>
        public static int Room(CareerState c, int port, string good) => Of(c.world, port, good) == PortTrade.Sells ? (int)Math.Floor(Used(c, port, good) + 1e-3f)
            : Math.Max(0, (int)Math.Floor(Most(c.world, port, good) - Used(c, port, good) + 1e-3f));

        /// <summary>What the player can buy now: the port has it, the hold takes it and the purse pays for it, t.</summary>
        public static int CanBuy(CareerState c, int port, string good) =>
            Math.Max(0, Math.Min(Math.Min(Stock(c, port, good), CareerHold.Free(c.ActiveShip)), c.money / Asks(good)));

        /// <summary>What the player can sell now, of their own only, t.</summary>
        public static int CanSell(CareerState c, int port, string good) => Math.Min(CareerHold.Count(c.ActiveShip, good), Room(c, port, good));

        /// <summary>At most so much; returns how much it was.</summary>
        public static int Buy(CareerState c, int port, string good, int tons)
        {
            tons = Math.Min(tons, CanBuy(c, port, good));
            if (tons <= 0 || !CareerHold.Load(c.ActiveShip, good, tons)) return 0;
            c.money -= tons * Asks(good);
            Count(c, port, good, tons);
            return tons;
        }

        /// <summary>At most so much; returns how much it was.</summary>
        public static int Sell(CareerState c, int port, string good, int tons)
        {
            tons = Math.Min(tons, CanSell(c, port, good));
            if (tons <= 0) return 0;
            var trade = Of(c.world, port, good);
            CareerHold.Unload(c.ActiveShip, good, tons);
            c.money += tons * Pays(trade, good);
            Count(c, port, good, trade == PortTrade.Sells ? -tons : tons);
            return tons;
        }

        static void Count(CareerState c, int port, string good, int tons)
        {
            float used = Math.Max(0f, Used(c, port, good) + tons);
            c.market.RemoveAll(k => (k.port == port && k.good == good) || Used(c, k.port, k.good) <= 0f);   // and what is made good is forgotten
            if (used > 0f) c.market.Add(new MarketCount { port = port, good = good, tons = used, time = c.time });
        }
    }
}
