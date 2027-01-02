using System;
using System.Collections.Generic;
using System.Globalization;
using SailingGame.MapGen;

namespace SailingGame.Career.Quests
{
    /// <summary>
    /// Finds in a career's world who plays a quest's roles (MECHANICS.md M22.20): the same world, quest and seed — the same
    /// parts. Distances are the shortest way by sea of a ship that grounds nowhere: the player's own ship changes nothing here,
    /// she is only warned (<see cref="QuestPilot"/>). Ships are only named: there are none in the career yet (#408).
    /// </summary>
    public static class QuestCast
    {
        /// <summary>Round a port's anchorage, off an island's coast, m.</summary>
        const float PortReach = 1000f, Offshore = 1000f;

        /// <param name="first">who plays the first role, its index in the world; −1: anyone</param>
        /// <summary>Null: the world has nobody for <paramref name="missing"/>, the farthest role looked for.</summary>
        public static List<QuestPart> Find(Quest quest, QuestSea sea, int seed, out string missing, int first = -1)
        {
            var world = sea.world;
            var parts = new List<QuestPart>();
            var ports = new HashSet<int>();
            foreach (var p in world.ports) ports.Add(p.island);
            uint roll = (uint)seed * 2654435761u ^ 0x9E3779B9u;
            foreach (char c in quest.def.id) roll = (roll ^ c) * 16777619u;
            int far = -1;
            bool found = Next(0);
            missing = found ? null : quest.def.roles[far].id;
            return found ? parts : null;

            bool Next(int k)
            {
                if (k == quest.def.roles.Length) return true;
                far = Math.Max(far, k);
                var role = quest.def.roles[k];
                int n = role.kind switch { "port" => world.ports.Count, "island" => world.islands.Count, "strait" => world.straits.Count, "bay" => 0, _ => 1 };
                // from a random one on, by a step that comes to each of them once
                int at = n > 0 ? (int)(Roll() % (uint)n) : 0, step = n > 1 ? 1 + (int)(Roll() % (uint)(n - 1)) : 1;
                if (k == 0 && first >= 0) { at = first; n = 1; }
                while (n > 1 && Common(step, n) > 1) step = step % (n - 1) + 1;
                for (int i = 0; i < n; i++, at = n > 1 ? (at + step) % n : at)
                {
                    var p = Part(role, at);
                    if (parts.Exists(o => o.kind == p.kind && o.index == p.index && p.index >= 0) || !Good(role, p)) continue;
                    parts.Add(p);
                    if (Next(k + 1)) return true;
                    parts.RemoveAt(parts.Count - 1);
                }
                return role.optional && Next(k + 1);
            }

            uint Roll() { roll ^= roll << 13; roll ^= roll >> 17; roll ^= roll << 5; return roll; }

            QuestPart Part(QuestRole role, int i)
            {
                var p = new QuestPart { role = role.id, kind = role.kind };
                switch (role.kind)
                {
                    case "port":
                        var port = world.ports[i];
                        p.index = i; p.name = port.name; p.x = port.site.anchorX; p.z = port.site.anchorZ; p.reach = PortReach;
                        break;
                    case "island":
                        var isl = world.islands[i];
                        p.index = i; p.name = isl.name; p.x = isl.x; p.z = isl.z; p.reach = isl.radius + Offshore;
                        break;
                    case "strait":
                        var s = world.straits[i];
                        p.index = i; p.x = s.x; p.z = s.z; p.reach = Math.Max(s.wide, PortReach);
                        break;
                }
                return p;
            }

            // the ways by sea last: they are dear, and most are refused before them
            bool Good(QuestRole role, QuestPart p) => QuestWord.In(QuestWord.Ships, role.kind) || Meets(role, p, false) && Meets(role, p, true);

            bool Meets(QuestRole role, QuestPart p, bool bySea)
            {
                foreach (string w in role.where)
                {
                    var a = w.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    var o = a.Length > 1 ? parts.Find(q => q.role == a[1]) : null;
                    bool good;
                    switch (a[0])
                    {
                        case "km":
                            good = o != null && Quest.Range(a[2], out int from, out int to) && Straight(p, o) <= to
                                && (!bySea || sea.Km(p, o) >= from && sea.Km(p, o) <= to);
                            break;
                        case "size": good = world.ports[p.index].role >= int.Parse(a[1], CultureInfo.InvariantCulture); break;
                        case "yard": good = CareerMarket.Yard(world.ports[p.index]); break;
                        case "sells": good = CareerMarket.Of(world, p.index, a[1]) == PortTrade.Sells; break;
                        case "needs": good = CareerMarket.Of(world, p.index, a[1]) == PortTrade.Needs; break;
                        case "beyond":
                            var start = parts.Find(q => q.role == a[2]);
                            good = o != null && start != null && (!bySea || sea.Through(start, p, o));
                            break;
                        case "faction": good = o != null && o.kind == "port" && world.ports[p.index].faction == world.ports[o.index].faction; break;
                        case "no_port": good = !ports.Contains(p.index); break;
                        case "like": good = o != null && o.kind == "island" && world.islands[p.index].type == world.islands[o.index].type; break;
                        case "open": good = !world.straits[p.index].hidden; break;
                        case "foreign": good = o != null && o.kind == "port" && world.straits[p.index].owner != world.ports[o.index].faction; break;
                        default: good = false; break;
                    }
                    if (!good) return false;
                }
                return true;
            }
        }

        static float Straight(QuestPart a, QuestPart b)
        {
            double dx = a.x - b.x, dz = a.z - b.z;
            return (float)(Math.Sqrt(dx * dx + dz * dz) / 1000);
        }

        static int Common(int a, int b) { while (b != 0) (a, b) = (b, a % b); return a; }
    }
}
