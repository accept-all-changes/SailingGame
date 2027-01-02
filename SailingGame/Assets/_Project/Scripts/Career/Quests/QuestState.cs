using System;
using System.Collections.Generic;
using System.Text;

namespace SailingGame.Career.Quests
{
    /// <summary>A quest under way, as the save keeps it, with its own copy of the definition. Changed only by
    /// <see cref="QuestRunner"/>.</summary>
    [Serializable]
    public sealed class QuestState
    {
        public QuestDef def = new QuestDef();
        /// <summary>From 1, no two of a career alike: whose a cargo is (<see cref="CargoLot.quest"/>).</summary>
        public int number;
        /// <summary>Who plays what; an optional role that was not found is not here.</summary>
        public List<QuestPart> parts = new List<QuestPart>();
        /// <summary>The situation, and the career's time it began.</summary>
        public string at = "";
        public double since;
        /// <summary>Of each stake, how many where.</summary>
        public List<QuestCount> tally = new List<QuestCount>();
        public List<QuestCount> notes = new List<QuestCount>();
        /// <summary>The "once" steps taken.</summary>
        public List<int> used = new List<int>();
        /// <summary>What has happened and is not answered yet: kept while the player thinks.</summary>
        public List<string> told = new List<string>();
        public bool over;
        /// <summary>At the end: the outcomes' ids.</summary>
        public List<string> outcomes = new List<string>();
        /// <summary>What the quest has asked of the game, in order, with the roles named by the world ("trust port:14 2").
        /// Trust and charts are not in the game yet: whoever brings them reads it here.</summary>
        public List<string> effects = new List<string>();
        /// <summary>So many of them are done: the money is paid.</summary>
        public int done;

        [NonSerialized] internal Quest quest;

        public QuestPart Part(string role)
        {
            foreach (var p in parts) if (p.role == role) return p;
            return null;
        }

        public int Count(string stake, string place) => Of(tally, stake, place);
        public int Note(string name) => Of(notes, name, "");

        static int Of(List<QuestCount> all, string of, string place)
        {
            foreach (var c in all) if (c.of == of && c.at == place) return c.n;
            return 0;
        }

        internal static void Set(List<QuestCount> all, string of, string place, int n)
        {
            foreach (var c in all) if (c.of == of && c.at == place) { c.n = n; return; }
            all.Add(new QuestCount { of = of, at = place, n = n });
        }

        /// <summary>For the check, which goes every way from one state: the definition and the parts are shared.</summary>
        internal QuestState Copy() => new QuestState
        {
            def = def, quest = quest, parts = parts, at = at, since = since, over = over,
            tally = tally.ConvertAll(c => new QuestCount { of = c.of, at = c.at, n = c.n }),
            notes = notes.ConvertAll(c => new QuestCount { of = c.of, at = c.at, n = c.n }),
            used = new List<int>(used), told = new List<string>(told),
            outcomes = new List<string>(outcomes), effects = new List<string>(effects),
        };

        /// <summary>The same for two states that go on alike.</summary>
        internal string Key()
        {
            var all = new List<string>();
            foreach (var c in tally) if (c.n != 0) all.Add(c.of + "." + c.at + "=" + c.n);
            foreach (var c in notes) if (c.n != 0) all.Add(c.of + "=" + c.n);
            foreach (int u in used) all.Add("#" + u);
            all.Sort(string.CompareOrdinal);
            return new StringBuilder(at).Append(over ? "! " : " ").Append(string.Join(" ", all)).ToString();
        }
    }

    /// <summary>A role and what plays it.</summary>
    [Serializable]
    public sealed class QuestPart
    {
        public string role = "", kind = "", name = "";
        /// <summary>In WorldData's list of its kind; −1: a ship.</summary>
        public int index = -1;
        /// <summary>World m; <see cref="reach"/> — this far from there is still the place itself.</summary>
        public float x, z, reach;
    }

    [Serializable]
    public sealed class QuestCount
    {
        public string of = "", at = "";
        public int n;
    }
}
