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
    /// the map. Up close she still sails empty (#414). A quest's lots are changed through <see cref="Quests.CareerQuests"/> only.
    /// </summary>
    public static class CareerHold
    {
        /// <summary>By ShipHull.shipClass: the tons her hold takes, by what she is for (guns, men and their stores fill a man-of-war),
        /// and what a full hold does to her: so much deeper, m, and this share of her speed. A convention of the game, stronger than
        /// in life (the user, 2027-01-02): a small ship feels her cargo by her draught and speed, a ship of the line by speed. Nobody
        /// needs more than WorldPlan.Great with a cargo, so that a great port takes every ship.</summary>
        static readonly Dictionary<string, (int tons, float deeper, float way)> Full = new Dictionary<string, (int, float, float)>
        {
            ["DutchShip"] = (350, 2.2f, 0.67f), ["Pinnace"] = (320, 2f, 0.69f), ["BonHommeRichard"] = (250, 1.2f, 0.73f),
            ["HMSPandora"] = (125, 1.2f, 0.76f), ["AleksandrFrigate"] = (125, 1f, 0.76f), ["HMSAjax"] = (140, 1.2f, 0.76f),
            ["HMSLeopard"] = (200, 1.1f, 0.77f), ["USSConstitution"] = (280, 0.6f, 0.78f),
            ["Ingermanland"] = (230, 1f, 0.78f), ["HMSAgamemnon"] = (265, 1f, 0.78f), ["AdmiraalDeRuyter"] = (300, 1f, 0.78f),
            ["HMSImplacable"] = (310, 0.6f, 0.79f), ["Bucentaure"] = (350, 1f, 0.79f),
            ["HMSVictoryV2"] = (400, 0.55f, 0.8f), ["SantisimaTrinidad2"] = (550, 0f, 0.8f),
        };
        /// <summary>A ship lighter than she should be rises at least so much for a hold's weight, m.</summary>
        const float Rises = 0.6f;

        static (int tons, float deeper, float way) Of(string shipClass) =>
            Full.TryGetValue(shipClass, out var f) ? f : (Mathf.RoundToInt(0.12f * ShipCard.TonsOf(shipClass)), 0.6f, 0.78f);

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

        /// <summary>A weight, t, over her own or under 0, makes her sit so much deeper, m.</summary>
        public static float Deeper(string shipClass, float weight)
        {
            var full = Of(shipClass);
            return full.tons > 0 ? weight / full.tons * (weight < 0f ? Mathf.Max(full.deeper, Rises) : full.deeper) : 0f;
        }

        /// <summary>And leaves her so much of her speed; over 1 when she is lighter.</summary>
        public static float Way(string shipClass, float weight)
        {
            var full = Of(shipClass);
            return full.tons > 0 ? Mathf.Pow(full.way, weight / full.tons) : 1f;
        }

        public static float Way(CareerShip ship) => Way(ship.shipClass, Weight(ship));

        /// <summary>She grounds in less water, m, as she is laden (ShipCollisions.SafeDepth); 0 — not known.</summary>
        public static float SafeDepth(CareerShip ship)
        {
            float empty = ShipCard.Find(ship.shipClass)?.safeDepth ?? 0f;
            return empty > 0f ? empty + Deeper(ship.shipClass, Weight(ship)) : 0f;
        }
    }
}
