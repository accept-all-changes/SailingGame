using System;
using System.Collections.Generic;

namespace SailingGame.Career.Quests
{
    /// <summary>
    /// Is a quest sound (MECHANICS.md M22.20): goes every way through it, each event coming or not, with and without each
    /// optional role, by the rules of <see cref="QuestRunner"/>. Needs no world.
    /// </summary>
    public static class QuestCheck
    {
        /// <summary>More states than this: something counts without an end.</summary>
        const int Most = 50000;

        /// <param name="states">how many there were</param>
        /// <returns>What is wrong, the file and the situation first; empty: nothing.</returns>
        public static List<string> Wrong(string json, string file, out int states)
        {
            states = 0;
            var wrong = new List<string>();
            var def = QuestDef.Read(json, file, wrong);
            if (def == null) return wrong;
            var quest = new Quest(def, file);
            wrong.AddRange(quest.wrong);
            if (wrong.Count > 0) return wrong;

            var taken = new HashSet<int>();
            var came = new HashSet<string>();
            var said = new HashSet<string>();
            void Say(string at, string what) { if (said.Add(at + what)) wrong.Add($"{file}, {at}: {what}"); }

            // what the player reads
            if (def.text == "") Say("text", "nothing tells what it is about");
            foreach (var s in def.situations) if (s.text == "") Say(s.id, "no text for the journal");
            foreach (var o in def.outcomes) if (o.text == "") Say("outcomes, " + o.id, "no text for the journal");
            foreach (var k in def.stakes) if (k.name == "" || k.told.Length == 0) Say("stakes, " + k.id, "no name, or nothing told of it");

            var optional = Array.FindAll(def.roles, r => r.optional);
            for (int without = 0; without < 1 << optional.Length; without++)
            {
                var parts = new List<QuestPart>();
                foreach (var r in def.roles)
                {
                    int o = Array.IndexOf(optional, r);
                    if (o < 0 || (without >> o & 1) == 0) parts.Add(new QuestPart { role = r.id, kind = r.kind });
                }
                states += Walk(quest, parts, taken, came, Say);
            }
            foreach (var s in quest.steps) if (!taken.Contains(s.id)) Say(s.at, $"never comes: \"{(s.when != null ? s.when.text : s.text)}\"");
            foreach (var o in quest.outcomes) if (!came.Contains(o.id)) Say("outcomes", $"never comes: {o.id}");
            return wrong;
        }

        static int Walk(Quest quest, List<QuestPart> parts, HashSet<int> taken, HashSet<string> came, Action<string, string> say)
        {
            var index = new Dictionary<string, int>();
            var all = new List<QuestState>();
            var back = new List<List<int>>();            // who leads here without the quest being given up
            int Put(QuestState s)
            {
                string key = s.Key();
                if (index.TryGetValue(key, out int i)) return i;
                index[key] = i = all.Count;
                all.Add(s);
                back.Add(new List<int>());
                return i;
            }
            var groups = new HashSet<string>();
            foreach (var o in quest.outcomes) if (o.group != "") groups.Add(o.group);

            Put(QuestRunner.Begin(quest, parts, 0));
            for (int i = 0; i < all.Count; i++)
            {
                if (all.Count > Most) { say(all[i].at, $"more than {Most} different states"); return all.Count; }
                var s = all[i];
                if (s.over)
                {
                    foreach (string id in s.outcomes) came.Add(id);
                    foreach (var k in quest.def.stakes)
                        if (k.kind == Quest.Cargo && s.Count(k.id, Quest.Aboard) > 0) say("outcomes", $"{k.id} is left aboard, nobody's: {s.Key()}");
                    foreach (string g in groups)
                    {
                        int n = 0;
                        foreach (var o in quest.outcomes) if (o.group == g && s.outcomes.Contains(o.id)) n++;
                        if (n != 1) say("outcomes", $"group \"{g}\" has {n} outcomes instead of one for {s.Key()}");
                    }
                    continue;
                }

                void Go(Quest.Step step, bool counts)
                {
                    taken.Add(step.id);
                    foreach (var a in step.acts)
                        if (a.name == "move" && a.args[1] != "all" && int.Parse(a.args[1]) > s.Count(a.args[0], a.args[2]))
                            say(step.at, $"\"{a.text}\" moves more than there is ({s.Count(a.args[0], a.args[2])})");
                    var to = s.Copy();
                    QuestRunner.Take(to, step, 0);
                    // true at any time, and taking it changes nothing of that: it would be taken for ever
                    if (step.when != null && !step.when.word.moment && !step.once && step.to == "" && QuestRunner.Fits(to, step.tests))
                        say(step.at, $"\"{step.when.text}\" repeats by itself: it needs an \"if\", \"once\" or \"to\"");
                    int j = Put(to);
                    if (counts) back[j].Add(i);
                }

                bool waits = s.at == Quest.End;          // for what is on its way
                foreach (var o in QuestRunner.Options(s)) { waits = true; Go(o, true); }
                foreach (var h in QuestRunner.Handlers(s))
                {
                    // about a role that is not there
                    if (Array.Exists(h.when.args, a => quest.Has(a) && s.Part(a) == null)) continue;
                    bool own = h.at != "always";
                    waits |= own && h.when.word.sure;
                    Go(h, own || h.to != Quest.End);
                }
                if (!waits) say(s.at, $"may wait here for ever: {s.Key()}");

                // the sea takes some of the cargo, once
                foreach (var k in quest.def.stakes)
                {
                    int some = Math.Max(1, k.amount / 4);
                    if (k.kind != Quest.Cargo || s.at == Quest.End || s.used.Contains(-1) || s.Count(k.id, Quest.Aboard) < some) continue;
                    var to = s.Copy();
                    to.used.Add(-1);
                    QuestRunner.Move(to, k.id, Quest.Aboard, "lost", some);
                    back[Put(to)].Add(i);
                }
            }

            // from everywhere there is a way to the end other than giving up
            var ends = new bool[all.Count];
            var look = new Stack<int>();
            for (int i = 0; i < all.Count; i++) if (all[i].over) { ends[i] = true; look.Push(i); }
            while (look.Count > 0) foreach (int i in back[look.Pop()]) if (!ends[i]) { ends[i] = true; look.Push(i); }
            for (int i = 0; i < all.Count; i++) if (!ends[i]) say(all[i].at, $"no way to the end from {all[i].Key()}");
            return all.Count;
        }
    }
}
