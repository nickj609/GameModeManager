// Included libraries
using CounterStrikeSharp.API.Core;
using Write = (string Sql, System.Collections.Generic.Dictionary<string, object?> Parameters);

// Declare namespace
namespace GameModeManager.Integrations.WeaponPaints
{
    // Define class
    // The StatTrak kills of the players who are here. WeaponPaints counts them in memory and writes them down only when the
    // player leaves, but wp_refresh, needed after every save, reads the count from the database again: the kills since they
    // joined were lost. So they're counted here too, by WeaponPaints' own rules, and saved with the skins.
    public sealed partial class WeaponPaintsData
    {
        // Define class properties
        private readonly Dictionary<string, Dictionary<(int Team, int Weapon), int>> _kills = new();   // By SteamID64. Game thread only

        // Define class methods
        // The weapon in the killer's hands is the one that counts, also for a grenade thrown before: WeaponPaints does the same
        public void OnDeath(EventPlayerDeath death)
        {
            if (death.Attacker is { IsValid: true, IsBot: false } player && death.Userid is { IsValid: true } victim && victim.Slot != player.Slot
                && player.PlayerPawn.Value?.WeaponServices?.ActiveWeapon.Value is { IsValid: true } weapon)
                CountKill(player.SteamID.ToString(), player.TeamNum, weapon.AttributeManager.Item.ItemDefinitionIndex);
        }

        // WeaponPaints writes its own count down as they leave
        public void OnDisconnect(EventPlayerDisconnect left)
        {
            if (left.Userid is { IsValid: true, IsBot: false } player)
                _kills.Remove(player.SteamID.ToString());
        }

        internal void CountKill(string steamId, int team, int weapon)
        {
            if (!_kills.TryGetValue(steamId, out var kills))
                _kills[steamId] = kills = new();
            kills[(team, weapon)] = kills.GetValueOrDefault((team, weapon)) + 1;
        }

        // On the game thread, before a save: a copy for the background task
        public Dictionary<(int Team, int Weapon), int> KillsOf(string steamId) => _kills.TryGetValue(steamId, out var kills) ? new(kills) : new();

        // On the game thread, once these are saved: only the kills since then are left
        public void KillsSaved(string steamId, Dictionary<(int Team, int Weapon), int> saved)
        {
            if (!_kills.TryGetValue(steamId, out var kills))
                return;
            foreach (var (weapon, count) in saved)
                if (kills.TryGetValue(weapon, out int now) && now > count)
                    kills[weapon] = now - count;
                else
                    kills.Remove(weapon);
        }

        // Ahead of the save's own statements, so it's the skin they had on that decides: StatTrak on, and not the plain weapon
        internal static List<Write> KillWrites(string steamId, Dictionary<(int Team, int Weapon), int> kills) => kills.Select(kill => new Write(
            "UPDATE wp_player_skins SET weapon_stattrak_count = weapon_stattrak_count + @kills " +
            "WHERE steamid = @steamid AND weapon_team = @team AND weapon_defindex = @weapon AND weapon_stattrak = 1 AND weapon_paint_id > 0",
            new() { ["@kills"] = kill.Value, ["@steamid"] = steamId, ["@team"] = kill.Key.Team, ["@weapon"] = kill.Key.Weapon })).ToList();
    }
}
