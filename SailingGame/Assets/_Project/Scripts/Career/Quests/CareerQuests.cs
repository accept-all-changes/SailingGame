using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailingGame.MapGen;
using UnityEngine;

namespace SailingGame.Career.Quests
{
    /// <summary>
    /// The quests of the career being played (MECHANICS.md M22.20): any number at once, kept in <see cref="CareerState.quests"/>.
    /// Main thread only. The player has no way to them yet: taking one, the choices and the end are #412.
    /// </summary>
    public static class CareerQuests
    {
        /// <summary>The world is looked at so often, s of real time.</summary>
        const float Every = 0.25f;
        /// <summary>An island is told from others this far off its shore, m, in these hours.</summary>
        const float Sight = 3000f, Dawn = 6f, Dusk = 19f;
        /// <summary>The wind is against her when it comes from within this of where she wants to go, degrees.</summary>
        const float Against = 45f;
        /// <summary>So many winds, so many days apart, stand for all of a world's.</summary>
        const int Winds = 25;
        const double WindsApart = 2.7;

        static Dictionary<string, Quest> all;
        static float next;

        /// <summary>The sound quests of Data/Resources/Quests, by id. A broken one is told of in the log and left out.</summary>
        public static Dictionary<string, Quest> All
        {
            get
            {
                if (all != null) return all;
                all = new Dictionary<string, Quest>();
                foreach (var file in Resources.LoadAll<TextAsset>("Quests"))
                {
                    var wrong = new List<string>();
                    var def = QuestDef.Read(file.text, file.name, wrong);
                    var quest = def != null ? new Quest(def, file.name) : null;
                    if (quest != null) wrong.AddRange(quest.wrong);
                    if (wrong.Count > 0) Debug.LogError("[Quest] " + string.Join("\n", wrong));
                    else all[def.id] = quest;
                }
                return all;
            }
        }

        /// <summary>Why the game cannot play it yet; null: it can.</summary>
        public static string NotYet(Quest quest)
        {
            foreach (var r in quest.def.roles) if (!r.optional && QuestWord.In(QuestWord.Ships, r.kind)) return $"no ships for \"{r.id}\"";
            foreach (var s in quest.steps) if (s.when != null && !s.when.word.ready) return $"nobody tells \"{s.when.text}\"";
            return null;
        }

        /// <summary>A quest that may be taken, as this world has it.</summary>
        public sealed class Offer
        {
            public Quest quest;
            /// <summary>Null: there is none, and why.</summary>
            public List<QuestPart> parts;
            public string why;
        }

        static QuestSea sea;

        /// <summary>Looks for a quest's places, in the background: the ways by sea take their time.</summary>
        public static Task<Offer> Find(CareerState career, string id, int seed)
        {
            if (!All.TryGetValue(id, out var quest)) return Task.FromResult(new Offer { why = "no such quest" });
            string why = NotYet(quest);
            if (why != null) return Task.FromResult(new Offer { quest = quest, why = why });
            if (sea == null || sea.world != career.world) sea = new QuestSea(career.world);
            var here = sea;
            return Task.Run(() =>
            {
                lock (here)
                {
                    var parts = QuestCast.Find(quest, here, seed, out string missing);
                    return new Offer { quest = quest, parts = parts, why = parts == null ? $"this world has nothing for \"{missing}\"" : null };
                }
            });
        }

        /// <summary>The player takes it, whatever ship she is in: what is wrong with the ship <see cref="Pilot"/> tells before.</summary>
        public static QuestState Begin(CareerState career, Offer offer)
        {
            if (offer.parts == null) return null;
            var s = QuestRunner.Begin(offer.quest, offer.parts, career.time);
            career.quests.Add(s);
            return s;
        }

        /// <summary>Who reckons ways for the ship sailed now, for an offer or a quest under way; another ship — another pilot.
        /// Null: her model is still being read, ask again.</summary>
        public static QuestPilot Pilot(CareerState career)
        {
            var card = UI.ShipCard.Find(career.ActiveShip.shipClass);
            var law = card?.Law();
            if (law == null) return null;
            // the winds this world has at all, not those to come: the same at any hour of the career
            var winds = new List<ShipWind>();
            for (int i = 0; i < Winds; i++)
            {
                var c = CareerClimate.At(career.world.seed, career.world.windAng, i * WindsApart);
                winds.Add(law.In(c.windFrom, c.windSpeed, UI.CareerMap.Faster));
            }
            return new QuestPilot(career.world, card.safeDepth, winds, UI.CareerMap.DaySeconds, UI.CareerMap.ShoalsTold);
        }

        /// <summary>Something happened to the player that quests may ask for: "ship.lost".</summary>
        public static void Tell(CareerState career, string what)
        {
            foreach (var s in career.quests) if (Runs(s)) QuestRunner.Tell(s, what);
            Look(career);
        }

        /// <summary>Call it every frame the career's time goes on.</summary>
        public static void Tick(CareerState career)
        {
            if (career.quests.Count == 0 || Mathf.Abs(Time.unscaledTime - next) < Every) return;
            next = Time.unscaledTime;
            Look(career);
        }

        /// <summary>Takes every step whose time has come, now.</summary>
        public static void Look(CareerState career)
        {
            if (career.quests.Count == 0) return;
            var world = new World(career);
            foreach (var s in career.quests)
                if (Runs(s) && QuestRunner.Tick(s, world))
                    Debug.Log($"[Quest] {s.def.id}: {(s.over ? "over, " + string.Join(", ", s.outcomes) : s.at)}");
        }

        static bool Runs(QuestState s)
        {
            if (s.over) return false;
            bool told = s.quest != null;
            if (QuestRunner.Ready(s)) return true;
            if (!told) Debug.LogError($"[Quest] {s.def.id} of the save stands still: {(s.quest.wrong.Count > 0 ? string.Join("\n", s.quest.wrong) : "no situation " + s.at)}");
            return false;
        }

        sealed class World : IQuestWorld
        {
            readonly CareerState career;
            public World(CareerState career) { this.career = career; }
            public double Time => career.time;

            public bool Holds(QuestPhrase when, QuestState s)
            {
                var p = when.args.Length > 0 ? s.Part(when.args[0]) : null;
                if (p == null) return false;
                double dx = p.x - career.x, dz = p.z - career.z, off = Math.Sqrt(dx * dx + dz * dz);
                switch (when.name)
                {
                    case "player.at": return off <= p.reach;
                    case "player.sees": return off <= p.reach + Sight && career.Hour >= Dawn && career.Hour <= Dusk;
                    case "wind.against":
                        return off > p.reach && Mathf.Abs(Mathf.DeltaAngle((float)(Math.Atan2(dx, dz) * 180 / Math.PI), career.Climate.windFrom)) < Against;
                    default: return false;
                }
            }
        }
    }
}
