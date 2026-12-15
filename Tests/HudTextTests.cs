using System;
using SneakHouse;

public static class HudTextTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    public static int Main()
    {
        int builds = 0;
        var quota = new HudText();
        Func<int, int, int, string> build = (d, c, q) => { builds++; return $"Day {d}  {c} / {q}"; };
        string first = quota.Get(2, 10, 40, build);
        Check(first == "Day 2  10 / 40", "Builds the label");
        Check(ReferenceEquals(quota.Get(2, 10, 40, build), first) && builds == 1, "Same numbers reuse the string");
        Check(quota.Get(2, 15, 40, build) == "Day 2  15 / 40" && builds == 2, "A changed number rebuilds");

        var cans = new HudText();
        Check(cans.Get(0, n => "Cans " + n) == "Cans 0", "Zero builds on first use");
        string again = cans.Get(0, n => "Cans " + n);
        Check(ReferenceEquals(again, cans.Get(0, n => "Cans " + n)), "Single-number form caches");

        var badge = new HudText();
        string label = "Grave Watch";
        string near = badge.Get(label, "  ", 12, "m");
        Check(near == "Grave Watch  12m", "Badge text");
        Check(ReferenceEquals(badge.Get(label, "  ", 12, "m"), near), "Badge reused while distance holds");
        Check(badge.Get("Cursed Drive", "  ", 12, "m") == "Cursed Drive  12m", "A different object rebuilds");

        Check(HudText.Percent(.345f) == 35 && HudText.Percent(1f) == 100 && HudText.Percent(0f) == 0, "Percent rounds like the 0% format");
        Console.WriteLine("PASS: " + checks + " HUD text cache assertions");
        return 0;
    }
}
