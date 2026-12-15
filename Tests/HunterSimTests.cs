using System;
using SneakHouse;

// Pinned checks for Tests/HunterSim.cs. Full experiment: ml/sim/run-hunter-sim.sh (`--report`).
public static class HunterSimTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--report")
        {
            string dir = args.Length > 1 ? args[1] : ".";
            string table = args.Length > 2 && args[2] != "-" ? args[2] : null;
            int seeds = args.Length > 3 ? int.Parse(args[3]) : 5;
            int episodes = args.Length > 4 ? int.Parse(args[4]) : 3000;
            int heldOut = args.Length > 5 ? int.Parse(args[5]) : 200;
            int perHouse = args.Length > 6 ? int.Parse(args[6]) : 5;
            HunterSim.Report(dir, table, seeds, episodes, heldOut, perHouse);
            return 0;
        }

        // Timeout is truncation, not failure: bootstrap instead of a terminal update (HunterDecision.EndMission).
        Check(HunterContract.IsTerminal(false) && !HunterContract.IsTerminal(true), "Only caught/escaped episodes are terminal");

        var houses = new HunterSim.House[30];
        for (int i = 0; i < houses.Length; i++)
        {
            houses[i] = HunterSim.House.Build(100000 + i, HunterSim.Rooms(100000 + i));
            for (int r = 0; r < houses[i].N; r++) Check(houses[i].Connected(0, r), "Every room reachable from the porch");
            Check(houses[i].Targets.Length == HunterSim.TargetCount, "Targets placed");
        }

        // Determinism: identical seeds give identical episodes (paired comparisons rely on it).
        HunterSim.Result a = HunterSim.Episode(houses[3], HunterSim.GoLastKnown, ThiefStyle.ForSkill(.5f, new Random(1)), 42);
        HunterSim.Result b = HunterSim.Episode(houses[3], HunterSim.GoLastKnown, ThiefStyle.ForSkill(.5f, new Random(1)), 42);
        Check(a.Caught == b.Caught && a.Time == b.Time && a.Decisions == b.Decisions, "Episode is deterministic");

        // Mask: no policy ever picks a masked action (random policy stresses every branch).
        HunterSim.Eval rnd = HunterSim.Evaluate("random", HunterSim.RandomAllowed, houses, 2, .5f, 3);
        Check(!rnd.MaskViolated && rnd.Decisions > 0, "Masked actions never chosen");

        // The sim is not degenerate: the hunter neither always nor never catches.
        HunterSim.Eval glk = HunterSim.Evaluate("glk", HunterSim.GoLastKnown, houses, 2, .5f, 3);
        HunterSim.Eval fsm = HunterSim.Evaluate("fsm", null, houses, 2, .5f, 3);
        Check(glk.Rate > .05 && glk.Rate < .95 && fsm.Rate > .02 && fsm.Rate < .98, "Catch rates are informative");
        Check(glk.Caught + glk.Escaped + glk.TimedOut == glk.N, "Every episode ends exactly one way");

        // Q-learning on train layouts only, greedy on held-out layouts; table stays in contract.
        QLearningHunter q = HunterSim.Train(1, 300, 0, 50, 100);
        Check(q.Episodes == 300 && QLearningHunter.TryParse(q.ToJson(), out _), "Sim-trained table round-trips the 48x6 contract");
        HunterSim.Eval greedy = HunterSim.Evaluate("q", HunterSim.Greedy(q), houses, 1, .5f, 3);
        Check(!greedy.MaskViolated, "Greedy Q respects the mask");
        Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "HUNTER SIM (30 held-out houses, pinned): GoLastKnown {0}/{1}, FSM {2}/{3}, random {4}/{5}, Q(300 ep) {6}/{7}",
            glk.Caught, glk.N, fsm.Caught, fsm.N, rnd.Caught, rnd.N, greedy.Caught, greedy.N));
        Console.WriteLine("PASS: " + checks + " hunter simulation assertions");
        return 0;
    }
}
