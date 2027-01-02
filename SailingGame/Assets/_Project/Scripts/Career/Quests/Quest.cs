using System;
using System.Collections.Generic;
using System.Globalization;

namespace SailingGame.Career.Quests
{
    /// <summary>
    /// A quest ready to run: every phrase of its <see cref="QuestDef"/> taken apart once. What does not read is in
    /// <see cref="wrong"/>, each with the file and the situation; such a quest is not to be run.
    /// </summary>
    public sealed class Quest
    {
        /// <summary>The last situation: not written in the file, every quest has it.</summary>
        public const string End = "end";
        /// <summary>A stake's kind, and its place, that are the hold of the player's ship.</summary>
        public const string Cargo = "cargo", Aboard = "aboard";

        public sealed class Step
        {
            /// <summary>Its number in the quest, for "once".</summary>
            public int id;
            public string at, text = "", to;
            /// <summary>Null: an option.</summary>
            public QuestPhrase when;
            public QuestTest[] tests;
            public QuestPhrase[] acts;
            public bool once;
        }

        public sealed class Situation
        {
            public string id, text;
            public Step[] options, on;
        }

        public sealed class Outcome
        {
            public string id, group;
            public QuestTest[] tests;
            public QuestPhrase[] acts;
        }

        public readonly QuestDef def;
        public readonly List<string> wrong = new List<string>();
        public readonly Step[] always;
        public readonly Dictionary<string, Situation> situations = new Dictionary<string, Situation>();
        public readonly Outcome[] outcomes;
        /// <summary>Every step, by <see cref="Step.id"/>.</summary>
        public readonly List<Step> steps = new List<Step>();

        readonly string file;
        readonly Dictionary<string, QuestRole> roles = new Dictionary<string, QuestRole>();
        readonly Dictionary<string, QuestStake> stakes = new Dictionary<string, QuestStake>();
        readonly HashSet<string> places = new HashSet<string>(), notes = new HashSet<string>();
        readonly List<(string at, string name, bool note)> asked = new List<(string, string, bool)>();

        public Quest(QuestDef def, string file)
        {
            this.def = def;
            this.file = file;
            if (!Name(def.id)) Bad("id", $"\"{def.id}\" is no name");
            foreach (var r in def.roles)
            {
                if (!Name(r.id) || roles.ContainsKey(r.id)) Bad("roles", $"\"{r.id}\" is no name, or there are two");
                else if (!QuestWord.In(QuestWord.Places, r.kind) && !QuestWord.In(QuestWord.Ships, r.kind)) Bad("roles", $"{r.id}: unknown kind \"{r.kind}\"");
                // only what is above it: the world is looked through in this order
                foreach (string w in r.where)
                {
                    var p = Phrase("roles, " + r.id, w, QuestWord.Where);
                    if (p != null && !QuestWord.In(p.word.kinds, r.kind)) Bad("roles, " + r.id, $"\"{w}\" is not said of a {r.kind}");
                    if (p != null && (p.name == "sells" || p.name == "needs") && !CareerGoods.Names.ContainsKey(p.args[0])) Bad("roles, " + r.id, $"\"{p.args[0]}\" is no good to carry");
                }
                roles[r.id] = r;
            }
            foreach (var s in def.stakes)
            {
                if (!Name(s.id) || stakes.ContainsKey(s.id)) Bad("stakes", $"\"{s.id}\" is no name, or there are two");
                if (s.amount <= 0 || !Name(s.at)) Bad("stakes", $"{s.id}: needs an amount and a place at first");
                if (s.kind == Cargo != CareerGoods.Names.ContainsKey(s.good)) Bad("stakes", $"{s.id}: \"{s.good}\" is no good to carry, or its kind is not \"{Cargo}\"");
                if (s.kind == Cargo && s.at == Aboard) Bad("stakes", $"{s.id}: is aboard before there is a choice");
                stakes[s.id] = s;
                places.Add(s.id + "." + s.at);
                foreach (string m in s.moving) asked.Add(("stakes", s.id + "." + m, false));
                foreach (string t in s.told) asked.Add(("stakes", s.id + "." + t.Split(' ')[0], false));
            }

            always = Array.ConvertAll(def.always, h => Of("always", h));
            foreach (var s in def.situations)
            {
                if (!Name(s.id) || s.id == End || situations.ContainsKey(s.id)) { Bad("situations", $"\"{s.id}\" is no name, or there are two"); continue; }
                situations[s.id] = new Situation
                {
                    id = s.id,
                    text = s.text,
                    options = Array.ConvertAll(s.options, o =>
                    {
                        if (o.text == "") Bad(s.id, "an option without a text");
                        if (o.to == "") Bad(s.id, $"option \"{o.text}\" leads nowhere");
                        return Add(new Step { at = s.id, text = o.text, tests = Tests(s.id, o.@if), acts = Acts(s.id, o.@do), to = o.to });
                    }),
                    on = Array.ConvertAll(s.on, h => Of(s.id, h)),
                };
                if (s.options.Length > 0 && s.text == "") Bad(s.id, "a choice without a text");
                if (s.options.Length + s.on.Length == 0) Bad(s.id, "nothing can happen here");
            }
            outcomes = Array.ConvertAll(def.outcomes, o =>
            {
                string at = "outcomes, " + o.id;
                if (!Name(o.id)) Bad("outcomes", $"\"{o.id}\" is no name");
                return new Outcome { id = o.id, group = o.group, tests = Tests(at, o.@if), acts = Acts(at, o.@do) };
            });
            if (!Array.Exists(def.outcomes, o => o.group != "")) Bad("outcomes", "no group: an end could come without any");

            if (!situations.ContainsKey(def.start)) Bad("start", $"no situation \"{def.start}\"");
            foreach (var s in steps) if (s.to != "" && s.to != End && !situations.ContainsKey(s.to)) Bad(s.at, $"no situation \"{s.to}\"");
            foreach (var (at, name, note) in asked)
                if (!(note ? notes : places).Contains(name)) Bad(at, note ? $"nobody writes the note \"{name}\"" : $"nothing is ever moved to \"{name}\"");
        }

        public bool Has(string role) => roles.ContainsKey(role);
        public string KindOf(string role) => roles.TryGetValue(role, out var r) ? r.kind : "";

        void Bad(string at, string what) => wrong.Add($"{file}, {at}: {what}");

        Step Add(Step s) { s.id = steps.Count; steps.Add(s); return s; }

        Step Of(string at, QuestHandler h)
        {
            if (h.to == "" && h.@do.Length == 0) Bad(at, $"\"{h.when}\" does nothing");
            foreach (string a in h.@do)
            {
                // she may have no room for it: a choice can be refused, what happens cannot
                var p = a.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 5 && p[0] == "move" && p[4] == Aboard && stakes.TryGetValue(p[1], out var s) && s.kind == Cargo) Bad(at, $"\"{a}\": a cargo comes aboard by a choice only");
            }
            return Add(new Step { at = at, when = Phrase(at, h.when, QuestWord.When), tests = Tests(at, h.@if), acts = Acts(at, h.@do), to = h.to, once = h.once });
        }

        static bool Name(string s)
        {
            if (string.IsNullOrEmpty(s) || s == "all" || s == "player") return false;
            foreach (char c in s) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_')) return false;
            return s[0] > '9';
        }

        static bool Number(string s, out int n) => int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n);

        internal static bool Range(string s, out int from, out int to)
        {
            to = 0;
            int dots = s.IndexOf("..", StringComparison.Ordinal);
            return Number(dots < 0 ? "" : s.Substring(0, dots), out from) && Number(s.Substring(dots + 2), out to) && from <= to;
        }

        QuestPhrase Phrase(string at, string text, Dictionary<string, QuestWord> language)
        {
            var parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || !language.TryGetValue(parts[0], out var word)) { Bad(at, $"unknown word in \"{text}\""); return null; }
            var p = new QuestPhrase { text = string.Join(" ", parts), name = parts[0], word = word, args = new string[parts.Length - 1] };
            Array.Copy(parts, 1, p.args, 0, p.args.Length);
            int k = 0;
            bool must = true;
            foreach (char c in word.args)
            {
                if (c == '?') { must = false; continue; }
                if (k >= p.args.Length)
                {
                    if (must) { Bad(at, $"\"{text}\": too little after the word"); return null; }
                    break;
                }
                if (!Fits(c, p.args[k])) { Bad(at, $"\"{text}\": \"{p.args[k]}\" does not belong here"); return null; }
                if (c == 'G') asked.Add((at, p.args[k], false));
                k++;
            }
            if (k < p.args.Length) { Bad(at, $"\"{text}\": too much after the word"); return null; }
            return p;
        }

        bool Fits(char c, string a)
        {
            switch (c)
            {
                case 'P': return QuestWord.In(QuestWord.Places, KindOf(a));
                case 'T': return KindOf(a) == "strait";
                case 'S': return QuestWord.In(QuestWord.Ships, KindOf(a));
                case 'R': return Has(a);
                case 'K': return stakes.ContainsKey(a);
                case 'G': { int dot = a.IndexOf('.'); return dot > 0 && stakes.ContainsKey(a.Substring(0, dot)) && Name(a.Substring(dot + 1)); }
                case 'N': return Number(a, out _);
                case 'A': return a == "all" || Number(a, out int n) && n > 0;
                case 'Q': return Range(a, out _, out _);
                default: return Name(a);
            }
        }

        QuestPhrase[] Acts(string at, string[] all) => Array.ConvertAll(all, a =>
        {
            var p = Phrase(at, a, QuestWord.Do);
            if (p == null) return null;
            if (p.name == "move") { asked.Add((at, p.args[0] + "." + p.args[2], false)); places.Add(p.args[0] + "." + p.args[3]); }
            if (p.name == "note") notes.Add(p.args[0]);
            return p;
        });

        /// <summary>"has role", "stake.place ≥ n", "note = n", "stake.place from..to".</summary>
        QuestTest[] Tests(string at, string[] all) => Array.ConvertAll(all, a =>
        {
            var p = a.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 2 && p[0] == "has")
            {
                if (!Has(p[1])) Bad(at, $"\"{a}\": no such role");
                return new QuestTest { role = p[1] };
            }
            var t = new QuestTest { from = int.MinValue, to = int.MaxValue };
            bool good = false;
            if (p.Length == 2) good = Range(p[1], out t.from, out t.to);
            else if (p.Length == 3 && Number(p[2], out int n))
            {
                good = true;
                switch (p[1])
                {
                    case "=": t.from = t.to = n; break;
                    case ">=": t.from = n; break;
                    case "<=": t.to = n; break;
                    case ">": t.from = n + 1; break;
                    case "<": t.to = n - 1; break;
                    default: good = false; break;
                }
            }
            if (!good) { Bad(at, $"\"{a}\" is no condition"); return t; }
            int dot = p[0].IndexOf('.');
            t.of = dot < 0 ? p[0] : p[0].Substring(0, dot);
            t.place = dot < 0 ? "" : p[0].Substring(dot + 1);
            if (dot >= 0 && !stakes.ContainsKey(t.of)) Bad(at, $"\"{a}\": no stake \"{t.of}\"");
            else asked.Add((at, p[0], dot < 0));
            return t;
        });
    }
}
