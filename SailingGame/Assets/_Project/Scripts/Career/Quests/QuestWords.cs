using System.Collections.Generic;

namespace SailingGame.Career.Quests
{
    /// <summary>One word of the quests' language and what goes after it.</summary>
    public sealed class QuestWord
    {
        /// <summary>One letter an argument: P — a role that is a place, T — a strait, S — a ship or ships, R — any role, K — a stake,
        /// G — stake.place, N — a whole number, A — a number or "all", Q — from..to, L — any name. After "?": may be left out.</summary>
        public readonly string args;
        /// <summary>It is bound to come, or is in the player's hands: a situation may wait for it alone.</summary>
        public readonly bool sure;
        /// <summary>It happens once and is told (<see cref="QuestRunner.Tell"/>); the others are true or not at any time.</summary>
        public readonly bool moment;
        /// <summary>The game can tell it today; a quest with any other does not begin yet.</summary>
        public readonly bool ready;
        /// <summary>For "where": the kinds of role it is said of.</summary>
        public readonly string kinds;

        QuestWord(string args, bool sure = false, bool moment = false, bool ready = false, string kinds = "")
        {
            this.args = args; this.sure = sure; this.moment = moment; this.ready = ready; this.kinds = kinds;
        }

        /// <summary>The whole language: a new word is added here, and is told in <see cref="CareerQuests"/>, done in
        /// <see cref="QuestRunner"/> or looked for in <see cref="QuestCast"/>.</summary>
        public static readonly Dictionary<string, QuestWord> When = new Dictionary<string, QuestWord>
        {
            ["player.at"] = new QuestWord("P", sure: true, ready: true),
            ["player.sees"] = new QuestWord("P", sure: true, ready: true),
            ["player.meets"] = new QuestWord("G", sure: true),
            ["player.quits"] = new QuestWord("", moment: true, ready: true),
            ["days"] = new QuestWord("N", sure: true, ready: true),          // since the situation began
            ["wind.against"] = new QuestWord("P", ready: true),
            ["threat.near"] = new QuestWord(""),
            ["ship.lost"] = new QuestWord("", moment: true, ready: true),    // the player's own; not told until a loss counts (#410)
            ["ship.at"] = new QuestWord("SP"),
            ["ship.gone"] = new QuestWord("S", moment: true),
            ["group.at"] = new QuestWord("GP"),
            ["group.slow"] = new QuestWord("G", moment: true),
            ["group.lost"] = new QuestWord("G", moment: true),               // one of them
            ["strait.closed"] = new QuestWord("T"),
            ["strait.open"] = new QuestWord("T"),
        };

        public static readonly Dictionary<string, QuestWord> Do = new Dictionary<string, QuestWord>
        {
            ["move"] = new QuestWord("KALL"),
            ["note"] = new QuestWord("L?N"),
            ["pay"] = new QuestWord("N"),
            ["pay_each"] = new QuestWord("GN"),
            ["trust"] = new QuestWord("RN"),
            ["chart"] = new QuestWord("P"),
            ["chart_unsure"] = new QuestWord("P"),
            ["repair"] = new QuestWord("PN"),
            ["fact"] = new QuestWord("RL"),
            ["offer"] = new QuestWord("L?G"),
            ["send"] = new QuestWord("LP"),                                  // a ship, or the ships at a place of a stake
            ["order"] = new QuestWord("KL"),
        };

        public static readonly Dictionary<string, QuestWord> Where = new Dictionary<string, QuestWord>
        {
            ["km"] = new QuestWord("RQ", kinds: "port island strait"),
            ["size"] = new QuestWord("N", kinds: "port"),                    // Port.role, at least
            ["yard"] = new QuestWord("", kinds: "port"),                     // CareerMarket
            ["sells"] = new QuestWord("L", kinds: "port"),                   // a good
            ["needs"] = new QuestWord("L", kinds: "port"),
            ["beyond"] = new QuestWord("TR", kinds: "port"),                 // the strait lies on the way there from that port
            ["faction"] = new QuestWord("R", kinds: "port ship ships"),
            ["no_port"] = new QuestWord("", kinds: "island"),
            ["like"] = new QuestWord("R", kinds: "island"),
            ["of"] = new QuestWord("R", kinds: "bay"),
            ["open"] = new QuestWord("", kinds: "strait"),                   // the chart shows it
            ["foreign"] = new QuestWord("R", kinds: "strait"),
            ["hired"] = new QuestWord("", kinds: "ship"),
            ["fast"] = new QuestWord("", kinds: "ship"),
            ["warship"] = new QuestWord("", kinds: "ship ships"),
            ["merchant"] = new QuestWord("", kinds: "ship ships"),
            ["count"] = new QuestWord("N", kinds: "ships"),
        };

        public const string Places = "port island bay strait", Ships = "ship ships";

        public static bool In(string kinds, string kind) => kind != "" && (" " + kinds + " ").Contains(" " + kind + " ");
    }

    /// <summary>A word with its arguments.</summary>
    public sealed class QuestPhrase
    {
        public string text, name;
        public QuestWord word;
        public string[] args;
    }

    /// <summary>One "if": a number of the tally or a note within bounds, or whether a role was found.</summary>
    public sealed class QuestTest
    {
        /// <summary>Empty <see cref="place"/>: a note. Empty both <see cref="place"/> and bounds of 1: see <see cref="role"/>.</summary>
        public string of, place;
        public string role;
        public int from, to;
    }
}
