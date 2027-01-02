using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SailingGame.Career.Quests
{
    // A quest as its file has it (Data/Resources/Quests/*.json, MECHANICS.md M22.20). Read by JsonUtility, and kept in the
    // save whole, so a quest begun goes on as it was whatever becomes of its file. Nothing here is null.

    [Serializable]
    public sealed class QuestDef
    {
        /// <summary>text: what the player is told before taking it.</summary>
        public string id = "", title = "", text = "";
        public QuestRole[] roles = new QuestRole[0];
        public QuestStake[] stakes = new QuestStake[0];
        /// <summary>The first situation.</summary>
        public string start = "";
        /// <summary>What counts in every situation.</summary>
        public QuestHandler[] always = new QuestHandler[0];
        public QuestSituation[] situations = new QuestSituation[0];
        public QuestOutcome[] outcomes = new QuestOutcome[0];

        static HashSet<string> keys;

        /// <summary>Null: not a quest's file, and why. JsonUtility passes over a key it does not know: here that is an error.</summary>
        public static QuestDef Read(string json, string file, List<string> wrong)
        {
            keys ??= Keys(typeof(QuestDef), new HashSet<string>());
            QuestDef def = null;
            try { def = JsonUtility.FromJson<QuestDef>(json); }
            catch (ArgumentException e) { wrong.Add($"{file}: {e.Message}"); return null; }
            if (def == null) { wrong.Add($"{file}: empty"); return null; }
            foreach (Match m in Regex.Matches(json, "(?<!\\\\)\"(\\w+)\"\\s*:"))
                if (!keys.Contains(m.Groups[1].Value)) wrong.Add($"{file}: unknown key \"{m.Groups[1].Value}\"");
            return def;
        }

        static HashSet<string> Keys(Type type, HashSet<string> to)
        {
            foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                to.Add(f.Name);
                var of = f.FieldType.IsArray ? f.FieldType.GetElementType() : f.FieldType;
                if (of.Namespace == type.Namespace) Keys(of, to);
            }
            return to;
        }
    }

    /// <summary>A place or a ship the quest needs, by what it must be; <see cref="QuestCast"/> finds one in the world.</summary>
    [Serializable]
    public sealed class QuestRole
    {
        /// <summary>name: what the place is to the player ("Замовник"); empty — the journal does not tell of it.</summary>
        public string id = "", kind = "", name = "";
        /// <summary>The quest goes without it where the world has none ("has" tells).</summary>
        public bool optional;
        public string[] where = new string[0];
    }

    /// <summary>What is at stake: so many of it, always the same sum, only moved from place to place.</summary>
    [Serializable]
    public sealed class QuestStake
    {
        /// <summary>kind "cargo": tons of a <see cref="good"/> (CareerGoods); what is "aboard" lies in the player's hold and may be thrown
        /// over at any time.</summary>
        public string id = "", name = "", kind = "", good = "";
        public int amount;
        /// <summary>Where it is at first.</summary>
        public string at = "";
        /// <summary>Places that are a way: the quest does not end while anything is there.</summary>
        public string[] moving = new string[0];
        /// <summary>The places the journal tells of, each with its words: "delivered доставлено".</summary>
        public string[] told = new string[0];
    }

    [Serializable]
    public sealed class QuestHandler
    {
        public string when = "";
        public string[] @if = new string[0], @do = new string[0];
        /// <summary>The next situation; empty: the same.</summary>
        public string to = "";
        public bool once;
    }

    [Serializable]
    public sealed class QuestOption
    {
        public string text = "";
        public string[] @if = new string[0], @do = new string[0];
        public string to = "";
    }

    [Serializable]
    public sealed class QuestSituation
    {
        public string id = "", text = "";
        public QuestOption[] options = new QuestOption[0];
        public QuestHandler[] on = new QuestHandler[0];
    }

    /// <summary>Told by the tally, not by the last situation. Of a named group exactly one comes at every end; the others
    /// (no group) come beside them, each by itself.</summary>
    [Serializable]
    public sealed class QuestOutcome
    {
        public string id = "", group = "", text = "";
        public string[] @if = new string[0], @do = new string[0];
    }
}
