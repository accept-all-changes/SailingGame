using System;
using System.Collections.Generic;
using SailingGame.UI;
using UnityEngine;

namespace SailingGame.Career
{
    /// <summary>What can be carried (MECHANICS.md M22.21). The id is what saves and quests keep.</summary>
    public static class CareerGoods
    {
        /// <summary>Id → how the player reads it.</summary>
        public static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            // for a yard
            ["timber"] = "деревина", ["canvas"] = "полотно", ["rigging"] = "снасті", ["iron"] = "залізо",
            // for people and fleets
            ["food"] = "харчі", ["shot"] = "порох і ядра",
            // to sell
            ["sugar"] = "цукор", ["tobacco"] = "тютюн", ["copper"] = "мідь", ["silver"] = "срібло",
        };
    }

    /// <summary>So much of one good in a ship's hold, of one owner.</summary>
    [Serializable]
    public sealed class CargoLot
    {
        public string good = "";
        public int tons;
        /// <summary>The quest it is carried for (<see cref="Quests.QuestState.number"/>); 0: the player's own. A quest's lot is counted
        /// for no other and is not the player's to sell.</summary>
        public int quest;
    }

    /// <summary>
    /// The holds of the career's ships (MECHANICS.md M22.21): what goes in and out, and what it does to her draught and way on
    /// the map and up close (#414, ShipHull.Load). A quest's lots are changed through <see cref="Quests.CareerQuests"/> only.
    /// </summary>
    public static class CareerHold
    {
        // One law for every ship, from her own measures (#414, the user): how high she rides empty and how deep full, and her hold is the
        // tons of water between the two, less what her guns and men take up.

        /// <summary>Empty she rides higher than she was built to by this share of her draught, from 0.5 m to 1 m.</summary>
        const float Rises = 0.13f, LeastRise = 0.5f, MostRise = 1f;
        /// <summary>Full she sinks under it by this share of the height of her lowest gun ports (the frigate Aleksandr's metre looked
        /// right to the user)…</summary>
        const float Sinks = 0.46f;
        /// <summary>…and they stay at least so far over a calm sea, m.</summary>
        public const float PortsDry = 0.5f;
        /// <summary>Out of the hold, t: a gun with its carriage, shot and powder, and a man with his stores.</summary>
        const float GunTakes = 2f, ManTakes = 0.3f;
        /// <summary>What a full hold's share of her own weight takes of her speed: way = 1 / (1 + this × √share).</summary>
        const float FullDrag = 0.75f;
        /// <summary>A full hold, low in her, leaves this share of her heel: from the wind, the waves and her own guns.</summary>
        const float FullHeels = 0.7f;

        /// <summary>By ShipHull.shipClass, as reckoned from her card: so much over and under the waterline she was built to, m, and the
        /// tons her hold takes.</summary>
        static readonly Dictionary<string, (float rises, float sinks, int tons)> holds = new Dictionary<string, (float, float, int)>();

        static (float rises, float sinks, int tons) Of(string shipClass)
        {
            if (holds.TryGetValue(shipClass, out var h)) return h;
            var card = ShipCard.Find(shipClass);
            if (card == null) return default;   // not remembered: the cards come with the scene
            h.rises = Mathf.Clamp(Rises * card.draft, LeastRise, MostRise);
            h.sinks = Mathf.Max(0f, Mathf.Min(Sinks * card.portHeight, card.portHeight - PortsDry));
            float between = ShipCard.TonsOf(shipClass) * (h.rises + h.sinks) / card.draft;
            h.tons = Mathf.Max(0, Mathf.RoundToInt((between - GunTakes * card.guns - ManTakes * card.crew) / 10f) * 10);
            return holds[shipClass] = h;
        }

        public static int Capacity(string shipClass) => Of(shipClass).tons;

        public static int Used(CareerShip ship)
        {
            int sum = 0;
            foreach (var l in ship.hold) sum += l.tons;
            return sum;
        }

        /// <summary>Under 0: another ship with less room has taken the place of hers.</summary>
        public static int Free(CareerShip ship) => Capacity(ship.shipClass) - Used(ship);

        public static int Count(CareerShip ship, string good, int quest = 0)
        {
            foreach (var l in ship.hold) if (l.good == good && l.quest == quest) return l.tons;
            return 0;
        }

        /// <summary>All of it or nothing: false — there is no room.</summary>
        public static bool Load(CareerShip ship, string good, int tons, int quest = 0)
        {
            if (!CareerGoods.Names.ContainsKey(good)) throw new ArgumentException($"no such good: {good}");
            if (tons < 0) throw new ArgumentOutOfRangeException(nameof(tons));
            if (tons > Free(ship)) return false;
            if (tons == 0) return true;
            var lot = ship.hold.Find(l => l.good == good && l.quest == quest);
            if (lot == null) ship.hold.Add(lot = new CargoLot { good = good, quest = quest });
            lot.tons += tons;
            return true;
        }

        /// <summary>Put ashore, sold or thrown over: how much there was of it, at most so much.</summary>
        public static int Unload(CareerShip ship, string good, int tons, int quest = 0)
        {
            if (tons < 0) throw new ArgumentOutOfRangeException(nameof(tons));
            var lot = ship.hold.Find(l => l.good == good && l.quest == quest);
            if (lot == null) return 0;
            tons = Math.Min(tons, lot.tons);
            if ((lot.tons -= tons) == 0) ship.hold.Remove(lot);
            return tons;
        }

        /// <summary>From one ship into another, whoever it belongs to: as much as there is and as has room there.</summary>
        public static int Shift(CareerShip from, CareerShip to, string good, int tons, int quest = 0)
        {
            if (from == to) return 0;
            tons = Math.Min(tons, Math.Min(Count(from, good, quest), Math.Max(0, Free(to))));
            if (tons <= 0) return 0;
            Load(to, good, tons, quest);
            return Unload(from, good, tons, quest);
        }

        // ------------------------------------------------------------------ what the weight does

        /// <summary>Over what she weighs with her guns and stores and an empty hold, t. Stores eaten and guns thrown over will be
        /// taken off here, and it will go under 0: she rises and is faster.</summary>
        public static float Weight(CareerShip ship) => Used(ship);

        /// <summary>With a weight, t, over her own or under 0, she sits so much deeper than she was built to, m (under 0: higher).</summary>
        public static float Deeper(string shipClass, float weight)
        {
            var hold = Of(shipClass);
            return hold.tons > 0 ? weight / hold.tons * (hold.rises + hold.sinks) - hold.rises : 0f;
        }

        /// <summary>And leaves her so much of her speed; over 1 when she is lighter.</summary>
        public static float Way(string shipClass, float weight)
        {
            int tons = Capacity(shipClass);
            float own = ShipCard.TonsOf(shipClass);
            return tons > 0 && own > 0f ? Mathf.Pow(1f + FullDrag * Mathf.Sqrt(tons / own), -weight / tons) : 1f;
        }

        public static float Way(CareerShip ship) => Way(ship.shipClass, Weight(ship));

        /// <summary>The share of her heel a weight, t, leaves her.</summary>
        public static float Heels(string shipClass, float weight)
        {
            int tons = Capacity(shipClass);
            return tons > 0 ? Mathf.Lerp(1f, FullHeels, weight / tons) : 1f;
        }

        /// <summary>She grounds in less water, m, as she is laden (ShipCollisions.SafeDepth); 0 — not known.</summary>
        public static float SafeDepth(CareerShip ship)
        {
            float empty = ShipCard.Find(ship.shipClass)?.safeDepth ?? 0f;
            return empty > 0f ? empty + Deeper(ship.shipClass, Weight(ship)) : 0f;
        }
    }
}
