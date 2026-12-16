// Included libraries
using System.Globalization;
using System.Text.RegularExpressions;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Entities;

// Declare namespace
namespace GameModeManager.Integrations.Store
{
    // Define class
    // How players earn credits, for the web panel's Store page: cs2-store's own rules from config.toml, and the credits
    // GameModeManager gives for K4-System missions. The page has no way to buy credits, so it says how to get them.
    public sealed partial class StoreData
    {
        // Define class properties
        // One [Credits."..."] table of config.toml: who it's for (a flag like @css/vip, a #group or "default") and its amounts
        private sealed record EarnRule(string Who, int Active, int Idle, int Kill);
        private sealed record Earning(int Every, List<EarnRule> Rules);

        private volatile Earning _earning = new(60, new());
        private MissionCreditSettings _missions = new();

        // Define class methods
        // Read in Connect(), with the rest of config.toml. The tables are in the order cs2-store checks them: the first one a
        // player matches is theirs, "default" for everyone else. A table without an amount takes the default's
        private static Earning ReadEarning(string config)
        {
            var tables = new List<(string Who, Dictionary<string, int> Values)>();
            Dictionary<string, int>? open = null;
            foreach (string line in config.Split('\n'))
            {
                Match table = Regex.Match(line, @"^\s*\[\s*Credits\s*\.\s*""([^""]+)""\s*\]");
                if (table.Success)
                {
                    open = new Dictionary<string, int>(StringComparer.Ordinal);
                    tables.Add((table.Groups[1].Value, open));
                    continue;
                }
                if (Regex.IsMatch(line, @"^\s*\["))
                {
                    open = null;
                    continue;
                }
                Match value = Regex.Match(line, @"^\s*(\w+)\s*=\s*(\d{1,9})\b");
                if (open != null && value.Success)
                    open[value.Groups[1].Value] = int.Parse(value.Groups[2].Value, CultureInfo.InvariantCulture);
            }

            Dictionary<string, int> usual = tables.FirstOrDefault(t => t.Who == "default").Values ?? new();
            int Get(Dictionary<string, int> values, string name) => values.TryGetValue(name, out int amount) ? amount : usual.GetValueOrDefault(name);
            var rules = tables.Select(t => new EarnRule(t.Who, Get(t.Values, "AmountActive"), Get(t.Values, "AmountInActive"), Get(t.Values, "AmountKill")))
                .Where(rule => rule.Who == "default" || rule.Who.StartsWith('@') || rule.Who.StartsWith('#'))
                .ToList();
            return new Earning(usual.GetValueOrDefault("IntervalActiveInActive", 60) is > 0 and var every ? every : 60, rules);
        }

        // On the game thread: the rule that's theirs
        private EarnRule? EarnRuleOf(SteamID id) =>
            _earning.Rules.FirstOrDefault(rule => rule.Who != "default" &&
                ((rule.Who.StartsWith('@') && AdminManager.PlayerHasPermissions(id, rule.Who)) || (rule.Who.StartsWith('#') && AdminManager.PlayerInGroup(id, rule.Who))))
            ?? _earning.Rules.FirstOrDefault(rule => rule.Who == "default");

        private Dictionary<string, string?> Earn(SteamID id, bool? vip)
        {
            var row = new Dictionary<string, string?>();
            AddEarning(row, id, vip);
            return row;
        }

        // The player's row of the page: what they earn every interval while playing and while idle, per kill, and for missions
        // (the smallest and largest amount, when GameModeManager gives any). Plus what VIPs earn, when that's more and they
        // aren't one: the page points them to VIP. Empty when config.toml has no credit rules
        private void AddEarning(Dictionary<string, string?> row, SteamID id, bool? vip)
        {
            Earning earning = _earning;
            if (EarnRuleOf(id) is { } mine)
            {
                row["earn.every"] = earning.Every.ToString(CultureInfo.InvariantCulture);
                row["earn.active"] = mine.Active.ToString(CultureInfo.InvariantCulture);
                row["earn.idle"] = mine.Idle.ToString(CultureInfo.InvariantCulture);
                row["earn.kill"] = mine.Kill.ToString(CultureInfo.InvariantCulture);
                if (vip != true && _vipFlag.Length > 0 && earning.Rules.FirstOrDefault(rule => rule.Who == _vipFlag) is { } vips && vips.Active > mine.Active)
                    row["earn.vip"] = vips.Active.ToString(CultureInfo.InvariantCulture);
            }
            MissionCreditSettings missions = _missions;
            int[] paid = new[] { missions.Easy, missions.Medium, missions.Hard, missions.Weekly }.Where(amount => amount > 0).ToArray();
            if (missions.Enabled && paid.Length > 0)
                row["earn.missions"] = paid.Min() == paid.Max() ? $"{paid.Min()}" : $"{paid.Min()}-{paid.Max()}";
        }
    }
}
