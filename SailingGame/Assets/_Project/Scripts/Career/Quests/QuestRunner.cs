using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SailingGame.Career.Quests
{
    /// <summary>What a quest asks of the world. Days and what was told it knows itself.</summary>
    public interface IQuestWorld
    {
        /// <summary>The career's time, days.</summary>
        double Time { get; }
        bool Holds(QuestPhrase when, QuestState state);
    }

    /// <summary>
    /// Runs quests (MECHANICS.md M22.20): the same rules for the game and for <see cref="QuestCheck"/>. A "when" is looked at
    /// as the world stands, so nothing is missed while the player thinks; what only happens once is kept until it is answered.
    /// </summary>
    public static class QuestRunner
    {
        /// <summary>Steps taken in one go at most; a sound quest never comes near.</summary>
        const int Passes = 16;

        public static QuestState Begin(Quest quest, List<QuestPart> parts, double time)
        {
            var s = new QuestState { def = quest.def, quest = quest, parts = parts, at = quest.def.start, since = time };
            foreach (var k in quest.def.stakes) QuestState.Set(s.tally, k.id, k.at, k.amount);
            return s;
        }

        /// <summary>Takes its definition apart after a load. False: this game cannot read it.</summary>
        public static bool Ready(QuestState s)
        {
            if (s.quest == null) s.quest = new Quest(s.def, s.def.id);
            return s.quest.wrong.Count == 0 && (s.at == Quest.End || s.quest.situations.ContainsKey(s.at));
        }

        // ------------------------------------------------------------------ the player and the world

        /// <summary>What the player may choose now.</summary>
        public static List<Quest.Step> Options(QuestState s)
        {
            var all = new List<Quest.Step>();
            if (!s.over && s.quest.situations.TryGetValue(s.at, out var here))
                foreach (var o in here.options) if (Fits(s, o.tests)) all.Add(o);
            return all;
        }

        /// <summary>False: it is not among <see cref="Options"/> (any more).</summary>
        public static bool Choose(QuestState s, Quest.Step option, double time)
        {
            if (!Options(s).Contains(option)) return false;
            Take(s, option, time);
            return true;
        }

        /// <summary>Something happened ("ship.lost", "group.lost convoy.with"): kept only if the quest asks for it somewhere.</summary>
        public static void Tell(QuestState s, string what)
        {
            if (!s.over && s.quest.steps.Exists(h => h.when != null && h.when.word.moment && h.when.text == what)) s.told.Add(what);
        }

        /// <summary>Takes every step whose time has come. True: something changed.</summary>
        public static bool Tick(QuestState s, IQuestWorld world)
        {
            for (int pass = 0; pass < Passes; pass++)
            {
                Quest.Step next = null;
                foreach (var h in Handlers(s)) if (Holds(s, h.when, world)) { next = h; break; }
                if (next == null) return pass > 0;
                Take(s, next, world.Time);
            }
            Debug.LogError($"[Quest] {s.def.id}, {s.at}: {Passes} steps in one go");
            return true;
        }

        // ------------------------------------------------------------------ the rules

        /// <summary>The handlers that count now, whatever the world says: those of every situation first. At the end only
        /// what brings home the rest.</summary>
        internal static IEnumerable<Quest.Step> Handlers(QuestState s)
        {
            if (s.over) yield break;
            foreach (var h in s.quest.always) if ((s.at != Quest.End || h.to == "") && Open(s, h)) yield return h;
            if (s.quest.situations.TryGetValue(s.at, out var here))
                foreach (var h in here.on) if (Open(s, h)) yield return h;
        }

        static bool Open(QuestState s, Quest.Step h) => !(h.once && s.used.Contains(h.id)) && Fits(s, h.tests);

        static bool Holds(QuestState s, QuestPhrase when, IQuestWorld world)
        {
            if (when.word.moment) return s.told.Contains(when.text);
            if (when.name == "days") return world.Time - s.since >= int.Parse(when.args[0], CultureInfo.InvariantCulture);
            // about an optional role that was not found: never
            foreach (string a in when.args) if (s.quest.Has(a) && s.Part(a) == null) return false;
            return world.Holds(when, s);
        }

        internal static bool Fits(QuestState s, QuestTest[] tests)
        {
            foreach (var t in tests)
            {
                if (t.role != null) { if (s.Part(t.role) == null) return false; continue; }
                int n = t.place == "" ? s.Note(t.of) : s.Count(t.of, t.place);
                if (n < t.from || n > t.to) return false;
            }
            return true;
        }

        internal static void Take(QuestState s, Quest.Step step, double time)
        {
            if (step.once) s.used.Add(step.id);
            if (step.when != null && step.when.word.moment) s.told.Remove(step.when.text);
            foreach (var a in step.acts) Act(s, a);
            if (step.to != "") { s.at = step.to; s.since = time; }
            if (s.at == Quest.End) Finish(s);
        }

        /// <summary>The end waits for what is still on its way.</summary>
        static void Finish(QuestState s)
        {
            foreach (var k in s.def.stakes) foreach (string m in k.moving) if (s.Count(k.id, m) > 0) return;
            s.over = true;
            s.told.Clear();
            foreach (var o in s.quest.outcomes)
            {
                if (!Fits(s, o.tests)) continue;
                s.outcomes.Add(o.id);
                foreach (var a in o.acts) Act(s, a);
            }
        }

        /// <summary>How many of a stake go from one place to another; never more than there are.</summary>
        internal static int Move(QuestState s, string stake, string from, string to, int n)
        {
            int have = s.Count(stake, from);
            n = Math.Min(n, have);
            QuestState.Set(s.tally, stake, from, have - n);
            QuestState.Set(s.tally, stake, to, s.Count(stake, to) + n);
            return n;
        }

        static void Act(QuestState s, QuestPhrase a)
        {
            switch (a.name)
            {
                case "move": Move(s, a.args[0], a.args[2], a.args[3], a.args[1] == "all" ? int.MaxValue : Int(a.args[1])); return;
                case "note": QuestState.Set(s.notes, a.args[0], "", a.args.Length > 1 ? Int(a.args[1]) : 1); return;
                case "pay_each": s.effects.Add("pay " + Number(Counted(s, a.args[0]) * Int(a.args[1]))); return;
            }
            string text = a.name;
            foreach (string arg in a.args)
            {
                var part = s.Part(arg);
                if (part != null) text += " " + part.kind + ":" + (part.index >= 0 ? Number(part.index) : part.role);
                else if (s.quest.Has(arg)) return;                     // of an optional role that was not found
                else text += " " + (a.name == "offer" && arg.Contains(".") ? Number(Counted(s, arg)) : arg);
            }
            s.effects.Add(text);
        }

        static int Counted(QuestState s, string stakeAndPlace)
        {
            int dot = stakeAndPlace.IndexOf('.');
            return s.Count(stakeAndPlace.Substring(0, dot), stakeAndPlace.Substring(dot + 1));
        }

        static int Int(string n) => int.Parse(n, CultureInfo.InvariantCulture);
        static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
