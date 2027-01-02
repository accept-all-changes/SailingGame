using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SailingGame.Career;
using SailingGame.Career.Quests;
using SailingGame.MapGen;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SailingGame.EditorTools
{
    /// <summary>
    /// The career's quests checked without the game (MECHANICS.md M22.20): each file goes every way through, quests broken on
    /// purpose are told of, every quest is cast and played at random in 20 worlds, one is played by the real world's own words
    /// and goes on alike after a save. In Temp, never in the player's slots.
    /// Unity.exe -batchmode -quit -projectPath … -executeMethod SailingGame.EditorTools.CareerQuestCheck.Run [-questSeeds N]
    /// </summary>
    public static class CareerQuestCheck
    {
        const string Folder = "Assets/_Project/Data/Resources/Quests";
        /// <summary>Random games of a quest in one world, and turns in one of them at most.</summary>
        const int Games = 200, Turns = 2000;

        static bool ok;

        [MenuItem("SailingGame/Check Career Quests")]
        public static void Run()
        {
            if (Application.isPlaying) { Debug.LogError("[QuestCheck] not while playing"); return; }
            int seeds = 20;
            var args = Environment.GetCommandLineArgs();
            int a = Array.IndexOf(args, "-questSeeds");
            if (a >= 0 && a + 1 < args.Length) seeds = int.Parse(args[a + 1]);

            string was = CareerSaves.Folder;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "CareerQuestCheck");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            CareerSaves.Folder = dir;
            ok = true;
            try
            {
                // the ships' cards are in the game's scene; their holds are remembered from it
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Project/Scenes/Game.unity", UnityEditor.SceneManagement.OpenSceneMode.Additive);
                foreach (var e in UnityEngine.Object.FindAnyObjectByType<UI.ShipSelectWindow>(FindObjectsInactive.Include).ships) CareerHold.Capacity(e.shipClass);
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
                Files();
                Broken();
                for (int seed = 1; seed <= seeds; seed++)
                {
                    var t = Stopwatch.StartNew();
                    var world = CareerWorld.Make(seed);
                    long made = t.ElapsedMilliseconds;
                    t.Restart();
                    string said = Dry(world, seed);
                    Markets(world, seed);
                    Debug.Log($"[QuestCheck] world {seed} in {made} ms, quests in {t.ElapsedMilliseconds} ms: {said}");
                    if (seed == 1) Played(world);
                }
            }
            catch (Exception e) { ok = false; Debug.LogException(e); }
            finally
            {
                if (CareerSaves.CurrentSlot > 0) CareerSaves.Delete(CareerSaves.CurrentSlot);
                CareerSaves.Folder = was;
            }
            Debug.Log(ok ? "[QuestCheck] OK" : "[QuestCheck] FAILED");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static string Text(string id) => File.ReadAllText($"{Folder}/{id}.json");

        static void Files()
        {
            var files = Directory.GetFiles(Folder, "*.json");
            foreach (string path in files)
            {
                string name = Path.GetFileName(path);
                var wrong = QuestCheck.Wrong(File.ReadAllText(path), name, out int states);
                Is(wrong.Count == 0, $"{name}: {states} states" + (wrong.Count == 0 ? "" : "\n" + string.Join("\n", wrong)));
            }
            Is(CareerQuests.All.Count == files.Length, $"the game reads all {files.Length}");
        }

        /// <summary>Each fault is told of, with the file and where it is.</summary>
        static void Broken()
        {
            var all = new (string what, string quest, string from, string to, string at, string says)[]
            {
                ("a mistyped key", "timber_for_yard", "\"once\"", "\"onec\"", "", "onec"),
                ("no such word", "timber_for_yard", "wind.against yard", "wind.agianst yard", "passage", "unknown word"),
                ("no such role", "timber_for_yard", "player.at halfway", "player.at halway", "transfer", "halway"),
                ("no such situation", "timber_for_yard", "\"to\": \"delayed\"", "\"to\": \"dleayed\"", "passage", "dleayed"),
                ("a mistyped place", "timber_for_yard", "timber.delivered < 15", "timber.delivred < 15", "yard", "timber.delivred"),
                ("an unknown note", "old_drawing", "by_rock = 1", "by_rokc = 1", "search", "by_rokc"),
                ("a hole in the outcomes", "timber_for_yard", "timber.delivered 1..14", "timber.delivered 1..3", "outcomes", "0 outcomes"),
                ("outcomes one over another", "timber_for_yard", "timber.delivered 15..39", "timber.delivered 15..40", "outcomes", "2 outcomes"),
                ("a tally told of a mistyped place", "timber_for_yard", "delivered доставлено", "delivred доставлено", "stakes", "timber.delivred"),
                ("a situation the journal is silent of", "timber_for_yard", "\"text\": \"Вези ліс до верфі.\",", "", "passage", "no text"),
                ("a cargo of nothing known", "timber_for_yard", "\"good\": \"timber\"", "\"good\": \"tinber\"", "stakes", "no good to carry"),
                ("a port that sells nothing known", "timber_for_yard", "sells timber", "sells tinber", "roles, source", "no good to carry"),
                ("a cargo that comes by itself", "timber_for_yard", "\"move timber 15 aboard runner\", \"send", "\"move timber 1 runner aboard\", \"send", "transfer", "by a choice only"),
                ("more than there is", "timber_for_yard", "move timber 40 source", "move timber 50 source", "loading", "more than there is"),
                ("a wait without an end", "disputed_convoy", "\"when\": \"days 5\"", "\"when\": \"threat.near\"", "wait", "for ever"),
                ("a step that repeats", "timber_for_yard", "\"when\": \"ship.at runner yard\", \"if\": [\"timber.runner > 0\"]", "\"when\": \"ship.at runner yard\"", "always", "repeats"),
                ("a situation nobody comes to", "disputed_convoy", "\"to\": \"hold\"", "\"to\": \"sail\"", "hold", "never comes"),
                ("no way to the end", "old_drawing", "{ \"when\": \"player.at giver\", \"to\": \"end\" }", "{ \"when\": \"player.at giver\", \"to\": \"home\" }", "home", "no way to the end"),
                ("a role before the one it is measured from", "timber_for_yard", "\"where\": [\"yard\", \"needs timber\"]", "\"where\": [\"km source 1..9\"]", "roles, yard", "source"),
            };
            foreach (var (what, quest, from, to, at, says) in all)
            {
                string good = Text(quest), bad = good.Replace(from, to);
                var wrong = QuestCheck.Wrong(bad, quest + ".json", out _);
                string told = wrong.Find(w => w.StartsWith(quest + ".json" + (at == "" ? "" : ", " + at)) && w.Contains(says));
                Is(bad != good && told != null, $"{what}: " + (told ?? "not told; " + string.Join(" | ", wrong)));
            }
            Is(QuestCheck.Wrong("{ \"id\": ", "cut.json", out _).Count > 0, "a file cut short");
        }

        // ------------------------------------------------------------------ twenty worlds

        /// <summary>Says yes to one question at a time.</summary>
        sealed class Chance : IQuestWorld
        {
            public double Time { get; set; }
            public string yes;
            public bool Holds(QuestPhrase when, QuestState state) => when.text == yes;
        }

        static string Dry(WorldData world, int seed)
        {
            var said = new List<string>();
            var rng = new System.Random(seed);
            var sea = new QuestSea(world);
            foreach (var quest in CareerQuests.All.Values)
            {
                string id = quest.def.id;
                var t = Stopwatch.StartNew();
                var parts = QuestCast.Find(quest, sea, seed, out string missing);
                if (parts == null) { Is(false, $"world {seed}, {id}: nothing for \"{missing}\""); continue; }
                long cast = t.ElapsedMilliseconds;
                var again = QuestCast.Find(quest, sea, seed, out _);
                if (again == null || !parts.Select(p => p.index).SequenceEqual(again.Select(p => p.index))) Is(false, $"world {seed}, {id}: cast otherwise the second time");
                var ends = new HashSet<string>();
                int longest = 0;
                for (int g = 0; g < Games; g++)
                {
                    var s = QuestRunner.Begin(quest, parts, 0);
                    var w = new Chance();
                    int turn = 0;
                    for (; !s.over && turn < Turns; turn++)
                    {
                        w.Time += rng.NextDouble();
                        w.yes = null;
                        var options = QuestRunner.Options(s);
                        if (options.Count > 0 && rng.Next(2) == 0) QuestRunner.Choose(s, options[rng.Next(options.Count)], w.Time);
                        else
                        {
                            var when = quest.steps[rng.Next(quest.steps.Count)].when;
                            // given up now and then only, or hardly any game would come to its end
                            if (when != null && when.word.moment && ((when.name != "player.quits" && when.name != "ship.lost") || rng.Next(20) == 0)) QuestRunner.Tell(s, when.text);
                            else w.yes = when?.text;
                        }
                        QuestRunner.Tick(s, w);
                    }
                    longest = Math.Max(longest, turn);
                    string wrong = !s.over ? $"not over in {Turns} turns, {s.at}" : null;
                    foreach (var k in quest.def.stakes)
                        if (s.tally.Where(c => c.of == k.id).Sum(c => c.n) != k.amount || s.tally.Exists(c => c.n < 0)) wrong = $"the tally of {k.id} does not add up";
                    foreach (var group in quest.def.outcomes.Where(o => o.group != "").GroupBy(o => o.group))
                        if (s.over && group.Count(o => s.outcomes.Contains(o.id)) != 1) wrong = $"group {group.Key}: {string.Join(", ", s.outcomes)}";
                    if (wrong != null) { Is(false, $"world {seed}, {id}, game {g}: {wrong}"); break; }
                    ends.UnionWith(s.outcomes);
                }
                said.Add($"{id} ({string.Join(", ", parts.Where(p => p.index >= 0).Select(p => $"{p.role} {(p.name != "" ? p.name : "№" + p.index)}"))}; outcomes {ends.Count}/{quest.outcomes.Length}, ≤ {longest} turns, cast in {cast} ms, {sea.Count} ways)");
            }
            return string.Join("; ", said);
        }

        /// <summary>Every good is sold somewhere and needed somewhere, and the first port has something to begin with.</summary>
        static void Markets(WorldData world, int seed)
        {
            var goods = CareerGoods.Names.Keys.ToList();
            var ports = Enumerable.Range(0, world.ports.Count).ToList();
            foreach (string g in goods)
                if (!ports.Exists(p => CareerMarket.Of(world, p, g) == PortTrade.Sells) || !ports.Exists(p => CareerMarket.Of(world, p, g) == PortTrade.Needs))
                    Is(false, $"world {seed}: {g} has no seller or no buyer");
            int first = world.startPort;
            if (first < 0) { Is(false, $"world {seed}: no first port"); return; }
            var c = CareerState.New("Market", world);
            var ways = (from p in ports
                        where p != first && world.ports[p].role >= 2
                        let dx = world.ports[p].site.anchorX - world.ports[first].site.anchorX
                        let dz = world.ports[p].site.anchorZ - world.ports[first].site.anchorZ
                        let km = Mathf.Sqrt(dx * dx + dz * dz) / 1000f
                        from g in goods
                        where CareerMarket.Of(world, first, g) == PortTrade.Sells && CareerMarket.Of(world, p, g) == PortTrade.Needs
                        let tons = Math.Min(CareerMarket.CanBuy(c, first, g), CareerMarket.Room(c, p, g))
                        select (p, g, km, tons, gain: tons * (CareerMarket.Pays(PortTrade.Needs, g) - CareerMarket.Asks(g)))).ToList();
            var near = ways.Where(w => w.km < 120f).OrderByDescending(w => w.gain).ToList();
            string best = near.Count == 0 ? "" : $"{near[0].tons} t of {near[0].g} to {world.ports[near[0].p].name}, {near[0].km:0} km, earns {near[0].gain}";
            Is(near.Count > 0 && near[0].gain >= 200, $"world {seed}: {near.Count} first trades within 120 km, the best: {best}");
        }

        // ------------------------------------------------------------------ the real words, and a save

        static void Played(WorldData world)
        {
            Is(CareerSaves.Begin(1, CareerState.New("Quests", world)), "a career begins");
            var career = CareerSaves.Current;
            var timber = CareerQuests.Find(career, "timber_for_yard", 1).Result;
            Is(CareerQuests.Begin(career, timber) == null, "ships are wanted: " + timber.why);
            var offer = CareerQuests.Find(career, "old_drawing", 5).Result;
            Warned(career, offer);
            var s = CareerQuests.Begin(career, offer);
            var other = CareerQuests.Begin(career, CareerQuests.Find(career, "old_drawing", 6).Result);
            Is(s != null && other != null, "two at once " + offer.why);
            if (s == null || other == null) return;

            Is(QuestRunner.Choose(s, QuestRunner.Options(s)[1], career.time) && s.at == "search", "the cape is chosen");
            To(career, s.Part("coast"), 1.0);          // midnight
            Is(s.at == "search", "nothing is seen by night");
            To(career, s.Part("coast"), 1.5);
            Is(s.at == "found" && QuestRunner.Options(s).Count == 1, "the coast is seen by day; no bay, no choice of one");

            string before = JsonUtility.ToJson(s);
            Is(CareerSaves.Close() && CareerSaves.Continue(1), "saved and read");
            career = CareerSaves.Current;
            Is(career.quests.Count == 2 && JsonUtility.ToJson(career.quests[0]) == before, "the quest is the same after it");
            CareerQuests.Look(career);                  // takes the definitions apart again
            foreach (var q in new[] { s, career.quests[0] })
            {
                // the one that was never saved and the one that was go on alike
                if (q == s) career.quests.Add(s);
                Is(QuestRunner.Choose(q, QuestRunner.Options(q)[0], career.time) && q.at == "home", "marked");
            }
            To(career, s.Part("giver"), 2.5);
            Is(s.over && JsonUtility.ToJson(s) == JsonUtility.ToJson(career.quests[0]), "both end alike: " + string.Join("; ", s.effects));
            Is(s.outcomes.Count == 1 && s.outcomes[0] == "right" && s.effects.Contains("pay 100"), "by the tally");
            Is(!career.quests[1].over, "the other quest is where it was");
            QuestRunner.Tell(career.quests[1], "player.quits");
            CareerQuests.Look(career);
            Is(career.quests[1].over && career.quests[1].outcomes.Contains("nothing"), "and is given up");

            Offered(career);

            string path = CareerSaves.PathOf(1);
            CareerSaves.Close();
            string text = File.ReadAllText(path);
            int at = text.IndexOf(",\"quests\":", StringComparison.Ordinal), end = text.IndexOf(",\"savedAt\":", StringComparison.Ordinal);
            File.WriteAllText(path, text.Remove(at, end - at));
            Is(CareerSaves.Continue(1) && CareerSaves.Current.quests != null && CareerSaves.Current.quests.Count == 0, "a save from before the quests");
            Traded();
            Laden();
        }

        /// <summary>What ports offer: from that very port, the same when asked again, gone once taken; the news of a choice, and one given up alone.</summary>
        static void Offered(CareerState career)
        {
            int ports = Math.Min(12, career.world.ports.Count), had = 0;
            var slow = Stopwatch.StartNew();
            long worst = 0;
            CareerQuests.Offer one = null, two = null;
            for (int p = 0; p < ports; p++)
            {
                slow.Restart();
                var all = CareerQuests.Offers(career, p).Result;
                worst = Math.Max(worst, slow.ElapsedMilliseconds);
                foreach (var o in all)
                {
                    if (o.parts == null) continue;
                    had++;
                    if (o.parts[0].index != p) Is(false, $"port {p} offers what port {o.parts[0].index} has");
                    if (one == null) one = o; else two ??= o;
                }
            }
            Is(one != null && two != null, $"{had} of {ports} ports offer something, the slowest in {worst} ms");
            if (one == null || two == null) return;
            var again = CareerQuests.Offers(career, one.parts[0].index).Result;
            Is(Array.Exists(again, o => o.parts != null && o.parts.Select(p => p.index).SequenceEqual(one.parts.Select(p => p.index))), "the same when asked again");
            Is(CareerQuests.Fresh(career, one), "it may be taken");
            var a = CareerQuests.Begin(career, one);
            var b = CareerQuests.Begin(career, two);
            Is(!CareerQuests.Fresh(career, one) && CareerQuests.Asks(a) && a.number != b.number, "taken: not offered again, and asks at once");
            CareerQuests.TakeNews(career);
            CareerQuests.Choose(career, a, QuestRunner.Options(a)[1]);
            Is(!CareerQuests.Asks(a) && CareerQuests.TakeNews(career) == null, "under way: nothing to tell");
            To(career, a.Part("coast"), Math.Floor(career.time) + 1.5);
            Is(CareerQuests.Asks(a) && CareerQuests.TakeNews(career) == a && CareerQuests.TakeNews(career) == null, "a choice is told of once");
            CareerQuests.Quit(career, a);
            Is(a.over && !b.over && CareerQuests.TakeNews(career) == a, "one is given up, the other goes on");
        }

        /// <summary>Bought, sold, run out of, made good with time, and kept in a save.</summary>
        static void Traded()
        {
            var c = CareerSaves.Current;
            c.ActiveShip.hold.Clear();
            c.market.Clear();
            c.money = 1500;
            var w = c.world;
            int Port(PortTrade t, string g) => Enumerable.Range(0, w.ports.Count).First(p => w.ports[p].role == 3 && CareerMarket.Of(w, p, g) == t);
            string good = CareerGoods.Names.Keys.First(g => g != "silver" && Enumerable.Range(0, w.ports.Count).Any(p => w.ports[p].role == 3 && CareerMarket.Of(w, p, g) == PortTrade.Sells)
                && Enumerable.Range(0, w.ports.Count).Any(p => w.ports[p].role == 3 && CareerMarket.Of(w, p, g) == PortTrade.Needs));
            int from = Port(PortTrade.Sells, good), to = Port(PortTrade.Needs, good), asks = CareerMarket.Asks(good), stock = CareerMarket.Stock(c, from, good);
            foreach (string g in CareerGoods.Names.Keys)
                if (!(CareerMarket.Pays(PortTrade.Takes, g) < CareerMarket.Asks(g) && CareerMarket.Asks(g) < CareerMarket.Pays(PortTrade.Needs, g))) Is(false, $"{g}: a port can be milked");
            int bought = CareerMarket.Buy(c, from, good, int.MaxValue);
            Is(bought > 0 && bought == Math.Min(Math.Min(stock, 1500 / asks), CareerHold.Capacity(c.ActiveShip.shipClass)) && c.money == 1500 - bought * asks
                && CareerHold.Count(c.ActiveShip, good) == bought && CareerMarket.Stock(c, from, good) == stock - bought, $"{bought} t of {good} bought for {bought * asks}");
            Is(CareerMarket.Buy(c, to, good, 1) == 0, "a port that needs it sells none");
            int back = CareerMarket.Sell(c, from, good, 1);
            Is(back == 1 && c.money < 1500 - (bought - 1) * asks && CareerMarket.Stock(c, from, good) == stock - bought + 1, "sold back at a loss");
            CareerMarket.Buy(c, from, good, 1);
            CareerHold.Unload(c.ActiveShip, good, 5);   // a full hold has no room
            CareerHold.Load(c.ActiveShip, good, 5, 77);
            int had = c.money, held = CareerHold.Count(c.ActiveShip, good), sold = CareerMarket.Sell(c, to, good, int.MaxValue);
            Is(sold > 0 && c.money == had + sold * CareerMarket.Pays(PortTrade.Needs, good) && c.money > 1500 && CareerHold.Count(c.ActiveShip, good, 77) == 5, $"{sold} t sold, {c.money} pesos now; a quest's cargo is not sold");
            int room = CareerMarket.Room(c, to, good);
            string market = JsonUtility.ToJson(c.market.Count > 0 ? c.market[0] : null);
            Is(CareerSaves.Close() && CareerSaves.Continue(1), "trade is saved and read");
            c = CareerSaves.Current;
            Is(c.market.Count == 2 && JsonUtility.ToJson(c.market[0]) == market && CareerMarket.Room(c, to, good) == room, "the ports remember it");
            c.time += 5;
            int half = CareerMarket.Stock(c, from, good);
            c.time += 5;
            Is(half > stock - bought && half <= stock && CareerMarket.Stock(c, from, good) == stock, $"made good: {stock - bought}, {half}, {stock} t");
            Is(new CareerState().money == 1500 && JsonUtility.FromJson<CareerState>("{}").money == 1500, "a save from before the money has the first purse");
        }

        /// <summary>The hold: room, owners, two quests with the same good, a save, and what the weight does.</summary>
        static void Laden()
        {
            var career = CareerSaves.Current;
            // the ships' cards are in the game's scene
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Project/Scenes/Game.unity", UnityEditor.SceneManagement.OpenSceneMode.Additive);
            foreach (var e in UnityEngine.Object.FindAnyObjectByType<UI.ShipSelectWindow>(FindObjectsInactive.Include).ships)
                if (e != null && !string.IsNullOrEmpty(e.shipClass))
                {
                    var full = new CareerShip { shipClass = e.shipClass };
                    int room = CareerHold.Capacity(e.shipClass);
                    CareerHold.Load(full, "iron", room);
                    float needs = CareerHold.SafeDepth(full), way = CareerHold.Way(full);
                    // a great port takes her empty; lighter than she should be, she rises and is faster
                    Is(room >= 60 && needs >= e.safeDepth && e.safeDepth + CareerHold.Deeper(e.shipClass, 0f) <= WorldPlan.Great && way >= 0.65f && way <= 0.81f
                        && CareerHold.Deeper(e.shipClass, -50f) < 0f && CareerHold.Way(e.shipClass, -50f) > 1f,
                        $"{e.shipClass}: {room} t, needs {needs:0.0} m full instead of {e.safeDepth:0.0}, {way:P0} of her speed; 50 t lighter {CareerHold.Deeper(e.shipClass, -50f):0.00} m, {CareerHold.Way(e.shipClass, -50f):P0}");
                }

            // up close: as deep as on the map, and her lowest guns over a calm sea (#414)
            foreach (var model in Resources.LoadAll<UI.ShipModel>(UI.ShipModel.Folder))
            {
                var hull = model.player.GetComponent<SailingGame.Ship.ShipHull>();
                float guns = model.player.GetComponent<SailingGame.Combat.ShipCannons>().LowestPort(hull);
                var laden = new CareerShip { shipClass = hull.shipClass };
                float empty = CareerHold.Deeper(hull.shipClass, 0f);
                CareerHold.Load(laden, "iron", CareerHold.Capacity(hull.shipClass));
                float deeper = CareerHold.Deeper(hull.shipClass, CareerHold.Weight(laden));
                Is(guns - deeper >= CareerHold.PortsDry - 0.001f && empty <= -0.5f && empty >= -1f && deeper > 0.4f, $"{hull.shipClass}: {empty:0.00}..{deeper:0.00} m deeper, her lowest guns {guns - empty:0.00}..{guns - deeper:0.00} m over the water");
                var made = UnityEngine.Object.Instantiate(model.player);
                try
                {
                    var h = made.GetComponent<SailingGame.Ship.ShipHull>();
                    UI.CareerVoyage.Lade(laden, h);
                    UI.CareerVoyage.Lade(laden, h);   // not twice as deep
                    Is(Mathf.Abs(SailingGame.Ship.ShipCollisions.SafeDepth(h) - CareerHold.SafeDepth(laden)) < 0.01f, $"{hull.shipClass}: grounds up close where she does on the map");
                }
                finally { UnityEngine.Object.DestroyImmediate(made); }
            }

            var ship = career.ActiveShip;
            ship.shipClass = "DutchShip";
            ship.hold.Clear();
            int most = CareerHold.Capacity("DutchShip"), own = most - 40;
            Is(CareerHold.Load(ship, "sugar", own) && !CareerHold.Load(ship, "sugar", 41) && CareerHold.Used(ship) == own, "no more than there is room for");
            QuestPart Port(string role, int i)
            {
                var p = career.world.ports[i];
                return new QuestPart { role = role, kind = "port", index = i, name = p.name, x = p.site.anchorX, z = p.site.anchorZ, reach = 1000f };
            }
            QuestState Timber(int yard)
            {
                var parts = new List<QuestPart> { Port("yard", yard), Port("source", 1), Port("halfway", 2), new QuestPart { role = "runner", kind = "ship", name = "runner" } };
                return CareerQuests.Begin(career, new CareerQuests.Offer { quest = CareerQuests.All["timber_for_yard"], parts = parts });
            }
            career.x = career.z = 0;
            QuestState one = Timber(0), two = Timber(3);
            Is(one.number != two.number && one.number > 0, "quests are told apart");
            var all = QuestRunner.Options(one)[0];
            Is(CareerQuests.TooMuch(career, one, all) == 0 && CareerQuests.Choose(career, one, all) && CareerHold.Free(ship) == 0, "40 t of timber aboard");
            var some = QuestRunner.Options(two)[2];
            Is(CareerQuests.TooMuch(career, two, some) == 15 && !CareerQuests.Choose(career, two, some) && two.at == "loading", "no room for the other's 15 t: refused, nothing changed");
            Is(CareerHold.Unload(ship, "sugar", 20) == 20 && CareerQuests.Choose(career, two, some), "room is made and it is taken");
            Is(CareerHold.Count(ship, "timber", one.number) == 40 && CareerHold.Count(ship, "timber", two.number) == 15 && CareerHold.Count(ship, "timber") == 0, "two quests and the player do not count each other's");

            string before = JsonUtility.ToJson(ship);
            Is(CareerSaves.Close() && CareerSaves.Continue(1), "the cargo is saved and read");
            career = CareerSaves.Current; ship = career.ActiveShip; one = career.quests[0]; two = career.quests[1];
            Is(JsonUtility.ToJson(ship) == before && ship.hold.Count == 3, "the hold is the same after it");

            CareerQuests.Look(career);
            Is(CareerQuests.Lose(career, two, "timber", 100) == 15 && two.Count("timber", "lost") == 15 && CareerHold.Count(ship, "timber", two.number) == 0, "thrown over");
            var second = new CareerShip { shipClass = "HMSPandora" };
            career.ships.Add(second);
            int iron = CareerHold.Capacity("HMSPandora") - 75;   // so much room is left
            CareerHold.Load(second, "iron", iron);
            Is(CareerHold.Shift(ship, second, "timber", 30, one.number) == 30 && CareerHold.Shift(ship, second, "sugar", 999) == 45 && CareerHold.Free(second) == 0, "shifted as much as has room");
            To(career, one.Part("yard"), 1.0);
            int purse = career.money;
            Is(one.at == "yard" && one.Count("timber", "delivered") == 40 && CareerHold.Count(ship, "timber", one.number) + CareerHold.Count(second, "timber", one.number) == 0, "delivered from both ships");
            Is(CareerQuests.Choose(career, one, QuestRunner.Options(one)[0]) && one.over && career.money == purse + 120, "and paid for, once");
            CareerQuests.Look(career);
            Is(career.money == purse + 120, "only once");
            Is(CareerHold.Used(ship) == own - 20 - 45 && CareerHold.Used(second) == iron + 45, "the player's own is where it was");
            UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
        }

        /// <summary>The ways of a small and of the largest ship to every port: the large one is warned of more, and never of a port
        /// that takes her (its role 3); the quest is offered her all the same.</summary>
        static void Warned(CareerState career, CareerQuests.Offer offer)
        {
            var ports = new List<QuestPart>();
            for (int i = 0; i < career.world.ports.Count; i++)
            {
                var p = career.world.ports[i];
                ports.Add(new QuestPart { role = "p" + i, kind = "port", index = i, name = p.name, x = p.site.anchorX, z = p.site.anchorZ, reach = 1000f });
            }
            string was = career.ActiveShip.shipClass;
            // the ships' cards are in the game's scene
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Project/Scenes/Game.unity", UnityEditor.SceneManagement.OpenSceneMode.Additive);
            var told = new List<int>();
            foreach (string ship in new[] { "DutchShip", "SantisimaTrinidad2" })
            {
                career.ActiveShip.shipClass = ship;
                // the game reads her model meanwhile; here nothing goes on while we wait, so she is made at once
                var card = UI.ShipCard.Find(ship);
                var made = card?.player;
                var pilot = CareerQuests.Pilot(career);
                if (made != null) UnityEngine.Object.DestroyImmediate(made.gameObject);
                Is(pilot != null, ship + " has a pilot" + (card == null ? ": no card" : ""));
                if (pilot == null) continue;
                var t = Stopwatch.StartNew();
                var ways = pilot.From(career.x, career.z, ports).Result;
                long ms = t.ElapsedMilliseconds;
                foreach (var w in ways.Where(w => w.Warning != null).Take(3)) Debug.Log($"[QuestCheck] {ship}: {w.Warning} ({w.shoals:0} m of shoals)");
                var far = ways.Where(w => w.found).OrderByDescending(w => w.km).First();
                Debug.Log($"[QuestCheck] {ship}: {ways.Count} ways in {ms} ms; the farthest {far.to.name}, {far.km:0} km, {far.days:0.0} days, {far.daysBad:0.0} in a bad wind");
                Is(ways.TrueForAll(w => w.found && w.days >= 0f && w.daysBad >= w.days), ship + " comes to every port");
                var wrong = ways.FindAll(w => w.shallow && career.world.ports[w.to.index].role == 3);
                Is(wrong.Count == 0, ship + " is not warned of the great ports" + string.Concat(wrong.Select(w => "; " + w.Warning)));
                told.Add(ways.Count(w => w.shallow));
                // the plan gives a middling port a fairway for middling ships: the warning must not say less
                var middling = ways.FindAll(w => w.shallow && career.world.ports[w.to.index].role == 2);
                Is(middling.TrueForAll(w => w.water >= WorldPlan.Middle - 1f), $"{ship}: fairways of {middling.Count} middling ports, the least {(middling.Count > 0 ? middling.Min(w => w.water) : 0f):0.0} m");
                Is(pilot.From(career.x, career.z, offer.parts).Result.Count == offer.parts.Count, ship + " is told of every place of the quest");
            }
            career.ActiveShip.shipClass = was;
            UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            Is(told.Count == 2 && told[1] > told[0], $"warnings of {string.Join(" and ", told)} ports");
        }

        static void To(CareerState career, QuestPart part, double time)
        {
            career.x = part.x;
            career.z = part.z;
            career.time = time;
            CareerQuests.Look(career);
        }

        static void Is(bool yes, string what)
        {
            Debug.Log($"[QuestCheck] {(yes ? "ok" : "FAILED")}: {what}");
            ok &= yes;
        }
    }
}
