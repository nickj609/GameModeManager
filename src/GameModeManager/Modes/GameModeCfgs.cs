// Declare namespace
namespace GameModeManager.Modes
{
    // Define class
    // What the game's own gamemode cfgs give the ConVars in ModeCfg.RuleConVars, for a server that has them only inside the game's
    // VPK, where they can't be read; a loose copy in its cfg folder counts instead of these. From the game's cfg folder as of
    // 26 Dec 2026: after a CS2 update that changes one, change it here.
    internal static class GameModeCfgs
    {
        // Define class properties
        private static readonly Dictionary<string, string> Texts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["gamemode_armsrace.cfg"] = """
                mp_maxrounds 0; mp_match_can_clinch 0; mp_roundtime 10; mp_roundtime_defuse 0; mp_roundtime_hostage 0;
                mp_timelimit 10; mp_friendlyfire 1; ff_damage_reduction_bullets 0.0; mp_teammates_are_enemies 0;
                mp_solid_teammates 2; mp_respawn_on_death_ct 1; mp_respawn_on_death_t 1; mp_randomspawn 1; mp_buytime 0;
                mp_buy_anywhere 0; mp_startmoney 0; mp_free_armor 2; mp_ct_default_primary ""; mp_t_default_primary "";
                mp_ct_default_secondary ""; mp_t_default_secondary ""; mp_weapons_allow_map_placed 0; sv_infinite_ammo 2;
                """,
            ["gamemode_casual.cfg"] = """
                mp_maxrounds 15; mp_match_can_clinch 1; mp_roundtime 3; mp_roundtime_defuse 2.25; mp_roundtime_hostage 2;
                mp_timelimit 0; mp_friendlyfire 1; ff_damage_reduction_bullets 0; mp_solid_teammates 2; mp_respawn_on_death_ct 0;
                mp_respawn_on_death_t 0; mp_randomspawn 0; mp_buytime 45; mp_buy_anywhere 0; mp_startmoney 1000; mp_free_armor 2;
                mp_ct_default_primary ""; mp_t_default_primary ""; mp_ct_default_secondary weapon_hkp2000;
                mp_t_default_secondary weapon_glock; mp_weapons_allow_map_placed 1; sv_infinite_ammo 0;
                """,
            ["gamemode_competitive.cfg"] = """
                mp_maxrounds 24; mp_match_can_clinch 1; mp_roundtime 1.92; mp_roundtime_defuse 1.92; mp_roundtime_hostage 1.92;
                mp_timelimit 0; mp_friendlyfire 1; ff_damage_reduction_bullets 0.33; mp_solid_teammates 1;
                mp_respawn_on_death_ct 0; mp_respawn_on_death_t 0; mp_randomspawn 0; mp_buytime 20; mp_buy_anywhere 0;
                mp_startmoney 800; mp_free_armor 0; mp_ct_default_primary ""; mp_t_default_primary "";
                mp_ct_default_secondary weapon_hkp2000; mp_t_default_secondary weapon_glock; mp_weapons_allow_map_placed 1;
                sv_infinite_ammo 0;
                """,
            ["gamemode_competitive2v2.cfg"] = """
                mp_maxrounds 16; mp_match_can_clinch 1; mp_roundtime 1.5; mp_roundtime_defuse 1.5; mp_roundtime_hostage 1.5;
                mp_timelimit 0; mp_friendlyfire 1; ff_damage_reduction_bullets 0.33; mp_solid_teammates 1;
                mp_respawn_on_death_ct 0; mp_respawn_on_death_t 0; mp_randomspawn 0; mp_buytime 20; mp_buy_anywhere 0;
                mp_startmoney 800; mp_free_armor 0; mp_ct_default_primary ""; mp_t_default_primary "";
                mp_ct_default_secondary weapon_hkp2000; mp_t_default_secondary weapon_glock; mp_weapons_allow_map_placed 1;
                sv_infinite_ammo 0;
                """,
            ["gamemode_deathmatch.cfg"] = """
                mp_maxrounds 0; mp_match_can_clinch 0; mp_roundtime 10; mp_roundtime_defuse 0; mp_roundtime_hostage 0;
                mp_timelimit 2; mp_friendlyfire 1; ff_damage_reduction_bullets 0.0; mp_teammates_are_enemies 1;
                mp_solid_teammates 1; mp_respawn_on_death_ct 1; mp_respawn_on_death_t 1; mp_randomspawn 1; mp_buytime 0;
                mp_buy_anywhere 1; mp_startmoney 0; mp_free_armor 2; mp_ct_default_primary ""; mp_t_default_primary "";
                mp_ct_default_secondary weapon_hkp2000; mp_t_default_secondary weapon_glock; mp_weapons_allow_map_placed 0;
                sv_infinite_ammo 2;
                """,
            ["gamemode_deathmatch_tmm.cfg"] = """
                mp_solid_teammates 2;
                """,
            ["gamemode_demolition.cfg"] = """
                mp_maxrounds 10; mp_match_can_clinch 1; mp_roundtime 1.25; mp_roundtime_defuse 0; mp_roundtime_hostage 0;
                mp_timelimit 0; mp_friendlyfire 1; ff_damage_reduction_bullets 0; mp_solid_teammates 2; mp_respawn_on_death_ct 0;
                mp_respawn_on_death_t 0; mp_randomspawn 0; mp_buytime 0; mp_buy_anywhere 0; mp_startmoney 0; mp_free_armor 2;
                mp_ct_default_primary ""; mp_t_default_primary ""; mp_ct_default_secondary ""; mp_t_default_secondary "";
                mp_weapons_allow_map_placed 0; sv_infinite_ammo 0;
                """,
            ["gamemode_dm_freeforall.cfg"] = """
                mp_maxrounds 0; mp_match_can_clinch 0; mp_roundtime 10; mp_roundtime_defuse 0; mp_roundtime_hostage 0;
                mp_timelimit 10; mp_friendlyfire 1; ff_damage_reduction_bullets 0.0; mp_teammates_are_enemies 1;
                mp_solid_teammates 0; mp_respawn_on_death_ct 1; mp_respawn_on_death_t 1; mp_randomspawn 1; mp_buytime 0;
                mp_buy_anywhere 1; mp_startmoney 0; mp_free_armor 2; mp_ct_default_primary ""; mp_t_default_primary "";
                mp_ct_default_secondary weapon_hkp2000; mp_t_default_secondary weapon_glock; mp_weapons_allow_map_placed 0;
                sv_infinite_ammo 2;
                """,
            ["gamemode_retakecasual.cfg"] = """
                mp_maxrounds 15; mp_match_can_clinch 1; mp_roundtime 3; mp_roundtime_defuse 2.25; mp_roundtime_hostage 2;
                mp_timelimit 0; mp_friendlyfire 1; ff_damage_reduction_bullets 0; mp_solid_teammates 2; mp_respawn_on_death_ct 0;
                mp_respawn_on_death_t 0; mp_randomspawn 0; mp_buytime 45; mp_buy_anywhere 1; mp_startmoney 0; mp_free_armor 0;
                mp_ct_default_primary ""; mp_t_default_primary ""; mp_ct_default_secondary weapon_hkp2000;
                mp_t_default_secondary weapon_glock; mp_weapons_allow_map_placed 1; sv_infinite_ammo 0;
                """,
            ["gamemode_rush.cfg"] = """
                mp_maxrounds 15; mp_match_can_clinch 1; mp_roundtime 0.67; mp_roundtime_defuse 0.67; mp_roundtime_hostage 0.67;
                mp_timelimit 0; mp_friendlyfire 1; ff_damage_reduction_bullets 0.33; mp_solid_teammates 1;
                mp_respawn_on_death_ct 0; mp_respawn_on_death_t 0; mp_randomspawn 0; mp_buytime 15; mp_buy_anywhere 0;
                mp_startmoney 800; mp_free_armor 0; mp_ct_default_primary ""; mp_t_default_primary "";
                mp_ct_default_secondary weapon_hkp2000; mp_t_default_secondary weapon_glock; mp_weapons_allow_map_placed 1;
                sv_infinite_ammo 0;
                """,

        };

        // Define class methods
        // That cfg's text, or null when it isn't one of the game's
        public static string? Text(string cfg) => Texts.GetValueOrDefault(cfg);
    }
}
