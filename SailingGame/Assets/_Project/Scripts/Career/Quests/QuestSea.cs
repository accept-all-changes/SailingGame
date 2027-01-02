using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailingGame.MapGen;

namespace SailingGame.Career.Quests
{
    /// <summary>The ways by sea between a world's places for a ship that grounds nowhere, each found once (WorldRoute, M22.7).
    /// Not for two threads at once: lock it.</summary>
    public sealed class QuestSea
    {
        public readonly WorldData world;
        WorldRoute route;
        readonly Dictionary<(string, string), (float km, List<(float x, float z)> way)> ways =
            new Dictionary<(string, string), (float, List<(float x, float z)>)>();

        public QuestSea(WorldData world) { this.world = world; }

        /// <summary>Ways found so far.</summary>
        public int Count => ways.Count;

        /// <summary>Infinite: there is no way.</summary>
        public float Km(QuestPart a, QuestPart b) => Way(a, b).km;

        /// <summary>The shortest way from one to the other goes through that strait.</summary>
        public bool Through(QuestPart a, QuestPart b, QuestPart strait)
        {
            var way = Way(a, b).way;
            return way != null && WorldRoute.Off(way, strait.x, strait.z) <= strait.reach;
        }

        (float km, List<(float x, float z)> way) Way(QuestPart a, QuestPart b)
        {
            string from = a.kind + a.index, to = b.kind + b.index;
            if (string.CompareOrdinal(from, to) > 0) { (a, b) = (b, a); (from, to) = (to, from); }
            if (ways.TryGetValue((from, to), out var known)) return known;
            route ??= new WorldRoute(world);
            var way = route.Find(a.x, a.z, b.x, b.z);
            return ways[(from, to)] = (way == null ? float.PositiveInfinity : Length(way) / 1000f, way);
        }

        internal static float Length(List<(float x, float z)> way) => way.Count < 2 ? 0f : WorldTacks.Lengths(way)[way.Count - 1];
    }

    /// <summary>A way of the player's ship to a place of a quest: what to tell before it is taken. About so long, no promise.</summary>
    public sealed class QuestPassage
    {
        public QuestPart to;
        /// <summary>False: no way at all.</summary>
        public bool found;
        public float km;
        /// <summary>In this world's usual wind, and in one of its bad ones (one time in ten it is longer still).</summary>
        public float days, daysBad;
        /// <summary>She goes aground on the way in: so much of it is too shallow, m, what the fairway has and what she needs, m.</summary>
        public bool shallow;
        public float shoals, water, needs;

        /// <summary>Null: nothing to warn of. Only a warning: the quest may be taken all the same.</summary>
        public string Warning
        {
            get
            {
                string name = to.name != "" ? to.name : to.kind == "strait" ? "Протока" : "Місце призначення";
                if (!found) return $"{name}: морем туди не дістатися";
                return shallow ? FormattableString.Invariant($"{name}: фарватер замілкий, {water:0.0} м. Кораблю треба {needs:0.0} м") : null;
            }
        }
    }

    /// <summary>
    /// Reckons ways for one ship: round what is too shallow for her, and how long in this world's winds (MECHANICS.md M22.20).
    /// </summary>
    public sealed class QuestPilot
    {
        readonly WorldData world;
        readonly float needs, daySeconds, told;
        readonly List<ShipWind> winds;
        WorldRoute route;

        /// <param name="needs">she grounds in less water, m (ShipCollisions.SafeDepth)</param>
        /// <param name="told">less of a way over shoals is not worth a word, m</param>
        public QuestPilot(WorldData world, float needs, List<ShipWind> winds, float daySeconds, float told)
        {
            this.world = world; this.needs = needs; this.winds = winds; this.daySeconds = daySeconds; this.told = told;
        }

        /// <summary>From a place in the world to each of those of a quest, in their order (ships are left out); in the background.</summary>
        public Task<List<QuestPassage>> From(double x, double z, List<QuestPart> parts) => Task.Run(() =>
        {
            var all = new List<QuestPassage>();
            lock (winds)
                foreach (var p in parts) if (QuestWord.In(QuestWord.Places, p.kind)) all.Add(To((float)x, (float)z, p));
            return all;
        });

        QuestPassage To(float x, float z, QuestPart to)
        {
            route ??= new WorldRoute(world, needs);
            var p = new QuestPassage { to = to, needs = needs };
            // off an island any deep water will do; a port and a strait are where they are
            var way = route.Find(x, z, to.x, to.z, to.kind == "island");
            if (way == null) return p;
            p.found = true;
            p.km = QuestSea.Length(way) / 1000f;
            var days = winds.ConvertAll(w => Detour.Time(way, w) / daySeconds);
            days.Sort();
            p.days = days[days.Count / 2];
            p.daysBad = days[days.Count * 9 / 10];

            // only where she is going: the shoals she may lie on now are no news
            var half = Second(way);
            p.shoals = route.OverShoals(half);
            p.shallow = p.shoals > told;
            if (p.shallow && WorldFloor.Of(world) is { } floor) p.water = Math.Min(needs, route.Fairway(to.x, to.z, floor, told));
            return p;
        }

        static List<(float x, float z)> Second(List<(float x, float z)> way)
        {
            var at = WorldTacks.Lengths(way);
            float middle = 0.5f * at[at.Length - 1];
            var half = new List<(float x, float z)> { WorldTacks.On(way, at, middle) };
            for (int i = 0; i < way.Count; i++) if (at[i] > middle) half.Add(way[i]);
            return half;
        }
    }
}
