using GameModeManager.Common;
using GameModeManager.Integrations.WeaponPaints;
using GameModeManager.Panel;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Integrations;

// The Skins page writes to WeaponPaints' own tables, so everything is checked first: only skins, stickers, charms and agents
// from WeaponPaints' item files, and wear, pattern, name tag and positions within the game's limits. A save that passes
// goes on to the database, which here is a cancelled one.
public sealed class WeaponPaintsTests : IDisposable
{
    private const string SteamId = "76561198000000000";
    private readonly CssFolder _css = new();

    public WeaponPaintsTests()
    {
        _css.Write("plugins/WeaponPaints/data/skins_en.json", """
            [
              { "weapon_defindex": 7, "weapon_name": "weapon_ak47", "paint": 0, "paint_name": "AK-47 | Default", "image": "ak47.png" },
              { "weapon_defindex": 7, "weapon_name": "weapon_ak47", "paint": "282", "paint_name": "AK-47 | Redline", "image": "ak47_282.png" },
              { "weapon_defindex": 507, "weapon_name": "weapon_knife_karambit", "paint": 0, "paint_name": "\u2605 Karambit", "image": "karambit.png" },
              { "weapon_defindex": 507, "weapon_name": "weapon_knife_karambit", "paint": 418, "paint_name": "\u2605 Karambit | Doppler", "image": "karambit_418.png" },
              { "weapon_defindex": 42, "weapon_name": "weapon_knife", "paint": 0, "paint_name": "Knife", "image": "knife.png" },
              { "weapon_defindex": "x", "weapon_name": "weapon_bad", "paint": 1, "paint_name": "Bad | Entry", "image": "" }
            ]
            """);
        _css.Write("plugins/WeaponPaints/data/skins_de.json", """
            [ { "weapon_defindex": 7, "weapon_name": "weapon_ak47", "paint": 282, "paint_name": "AK-47 | Rote Linie", "image": "ak47_282.png" } ]
            """);
        _css.Write("plugins/WeaponPaints/data/stickers_en.json", """
            [
              { "id": 1, "name": "Sticker | Shooter (Foil)", "image": "s1.png" },
              { "id": 2, "name": "Sticker | Crown (Foil)", "image": "s2.png" },
              { "id": 3, "name": "Sticker | Howl", "image": "s3.png" },
              { "id": 0, "name": "Sticker | None", "image": "" }
            ]
            """);
        _css.Write("plugins/WeaponPaints/data/keychains_en.json", """[ { "id": 10, "name": "Charm | Lil' Squirt", "image": "c10.png" } ]""");
        _css.Write("plugins/WeaponPaints/data/agents_en.json", """
            [
              { "model": "tm_leet/tm_leet_variantg", "agent_name": "Ground Rebel | Elite Crew", "image": "agent-5036.png", "team": 2 },
              { "model": "ctm_st6/ctm_st6_variante", "agent_name": "Seal Team 6 Soldier", "image": "agent-4619.png", "team": 3 }
            ]
            """);
    }

    public void Dispose() => _css.Dispose();

    private (WeaponPaintsData WeaponPaints, PluginDatabase Database) Connected(string language = "en")
    {
        _css.Write("configs/plugins/WeaponPaints/WeaponPaints.json", $$"""
            { "SkinsLanguage": "{{language}}", "DatabaseHost": "127.0.0.1", "DatabasePort": 9, "DatabaseName": "wp", "DatabaseUser": "u", "DatabasePassword": "p" }
            """);
        var weaponPaints = new WeaponPaintsData();
        var (database, problem) = weaponPaints.Connect();
        Assert.Null(problem);
        return (weaponPaints, database!);
    }

    private static PanelCommand Command(params (string Key, string Value)[] args) => new() { Args = args.ToDictionary(a => a.Key, a => a.Value) };

    private static PanelCommand Skin(params (string Key, string Value)[] changes)
    {
        PanelCommand command = Command(("weapon", "7"), ("paint", "282"), ("team", "t"), ("wear", "0.15"), ("seed", "500"), ("nametag", "Mine"), ("stattrak", "true"));
        foreach (var (key, value) in changes)
            command.Args[key] = value;
        return command;
    }

    private async Task<string> Refusal(PanelCommand command)
    {
        var (weaponPaints, database) = Connected();
        PanelResult result = await weaponPaints.SaveAsync(database, SteamId, command, CancellationToken.None);
        Assert.False(result.Ok);
        return result.Message;
    }

    private async Task ReachesTheDatabase(PanelCommand command)
    {
        var (weaponPaints, database) = Connected();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        PanelResult? result = null;
        Exception? error = await Record.ExceptionAsync(async () => result = await weaponPaints.SaveAsync(database, SteamId, command, cancelled.Token));
        Assert.True(error is OperationCanceledException, $"Expected the save to reach the database, got: {result?.Message ?? error?.ToString()}");
    }

    [Fact]
    public async Task ListsAWeaponsFinishes()
    {
        var (weaponPaints, database) = Connected();
        PanelResult result = await weaponPaints.ReadAsync(database, SteamId, Command(("view", "items"), ("weapon", "7")), CancellationToken.None);
        Assert.True(result.Ok);
        Assert.Equal(new[] { "0 Default ak47.png", "282 Redline ak47_282.png" }, result.Data!.Rows.Select(r => $"{r["paint"]} {r["name"]} {r["image"]}"));

        result = await weaponPaints.ReadAsync(database, SteamId, Command(("view", "items"), ("weapon", "507")), CancellationToken.None);
        Assert.Equal(new[] { "Default", "Doppler" }, result.Data!.Rows.Select(r => r["name"]));

        // WeaponPaints' own default knife isn't a pick, nor an entry it can't read
        foreach (string weapon in new[] { "42", "999", "x" })
            Assert.Equal("That weapon isn't offered.", (await weaponPaints.ReadAsync(database, SteamId, Command(("view", "items"), ("weapon", weapon)), CancellationToken.None)).Message);
    }

    // SkinsLanguage becomes part of a file name: anything but a plain language code is English
    [Theory]
    [InlineData("de", "Rote Linie")]
    [InlineData("en", "Redline")]
    [InlineData("../de", "Redline")]
    [InlineData("..\\\\de", "Redline")]
    [InlineData("de/../../../../de", "Redline")]
    [InlineData("", "Redline")]
    [InlineData("abcdefghijk", "Redline")]
    public async Task ReadsSkinsInAPlainLanguageOnly(string language, string finish)
    {
        var (weaponPaints, database) = Connected(language);
        PanelResult result = await weaponPaints.ReadAsync(database, SteamId, Command(("view", "items"), ("weapon", "7")), CancellationToken.None);
        Assert.Contains(result.Data!.Rows, r => r["name"] == finish);
    }

    [Fact]
    public async Task FindsStickersByName()
    {
        var (weaponPaints, database) = Connected();
        PanelResult result = await weaponPaints.ReadAsync(database, SteamId, Command(("view", "stickers"), ("search", "FOIL"), ("page", "99")), CancellationToken.None);
        Assert.Equal(new[] { "Shooter (Foil)", "Crown (Foil)" }, result.Data!.Rows.Select(r => r["name"]));
        Assert.Equal(1, result.Data.Page);   // There's only one page
        Assert.Equal(2, result.Data.Total);

        result = await weaponPaints.ReadAsync(database, SteamId, Command(("view", "stickers"), ("search", "shooter foil")), CancellationToken.None);
        Assert.Equal(new[] { "1" }, result.Data!.Rows.Select(r => r["id"]));

        result = await weaponPaints.ReadAsync(database, SteamId, Command(("view", "charms")), CancellationToken.None);
        Assert.Equal(new[] { "Lil' Squirt" }, result.Data!.Rows.Select(r => r["name"]));
    }

    [Theory]
    [InlineData("weapon", "8", "That skin isn't offered.")]
    [InlineData("paint", "283", "That skin isn't offered.")]
    [InlineData("weapon", "x", "That skin isn't offered.")]
    [InlineData("team", "spectator", "Choose T, CT or both.")]
    [InlineData("team", "", "Choose T, CT or both.")]
    [InlineData("wear", "1.01", "Wear goes from 0 to 1.")]
    [InlineData("wear", "-0.1", "Wear goes from 0 to 1.")]
    [InlineData("wear", "NaN", "Wear goes from 0 to 1.")]
    [InlineData("wear", "Infinity", "Wear goes from 0 to 1.")]
    [InlineData("wear", "0,5", "Wear goes from 0 to 1.")]
    [InlineData("wear", "", "Wear goes from 0 to 1.")]
    [InlineData("seed", "1001", "The pattern goes from 0 to 1000.")]
    [InlineData("seed", "-1", "The pattern goes from 0 to 1000.")]
    [InlineData("seed", "1.5", "The pattern goes from 0 to 1000.")]
    [InlineData("nametag", "123456789012345678901", "A name tag can be up to 20 characters.")]
    [InlineData("nametag", "two\nlines", "A name tag can be up to 20 characters.")]
    [InlineData("nametag", "bell\u0007", "A name tag can be up to 20 characters.")]
    public async Task RefusesSkinsOutsideTheGamesLimits(string key, string value, string problem) =>
        Assert.Equal(problem, await Refusal(Skin((key, value))));

    [Theory]
    [InlineData("4;0;0;0;1;0", "That sticker isn't offered.")]
    [InlineData("0;0;0;0;1;0", "That sticker isn't offered.")]
    [InlineData("x;0;0;0;1;0", "That sticker isn't offered.")]
    [InlineData("1;0;0;0;1", "That sticker isn't offered.")]
    [InlineData("1;0;0;0;1;0;0", "That sticker isn't offered.")]
    [InlineData("1;x;0;0;1;0", "That sticker's size or position isn't a number.")]
    [InlineData("1;NaN;0;0;1;0", "That sticker's size or position isn't a number.")]
    [InlineData("1;0;0;0;;0", "That sticker's size or position isn't a number.")]
    public async Task RefusesStickersWeaponPaintsDoesntHave(string sticker, string problem) =>
        Assert.Equal(problem, await Refusal(Skin(("attachments", "true"), ("stickers", sticker))));

    [Theory]
    [InlineData("11;0;0;0;0", "That charm isn't offered.")]
    [InlineData("10;0;0;0", "That charm isn't offered.")]
    [InlineData("10;a;0;0;1", "That charm's position or pattern isn't a number.")]
    [InlineData("10;0;0;0;100001", "That charm's position or pattern isn't a number.")]
    [InlineData("10;0;0;0;-1", "That charm's position or pattern isn't a number.")]
    public async Task RefusesCharmsWeaponPaintsDoesntHave(string charm, string problem) =>
        Assert.Equal(problem, await Refusal(Skin(("attachments", "true"), ("charm", charm))));

    [Fact]
    public async Task SavesSkinsWithinTheLimits()
    {
        await ReachesTheDatabase(Skin());
        await ReachesTheDatabase(Skin(("team", "both"), ("wear", "1"), ("seed", "0"), ("nametag", "")));
        await ReachesTheDatabase(Skin(("nametag", "12345678901234567890")));
        await ReachesTheDatabase(Skin(("nametag", "'\"; DROP TABLE x--")));   // Written through a parameter
        await ReachesTheDatabase(Skin(("weapon", "507"), ("paint", "418"), ("team", "ct")));
        await ReachesTheDatabase(Skin(("remove", "true"), ("paint", "")));
        // Out-of-range positions are kept to the game's, not refused
        await ReachesTheDatabase(Skin(("attachments", "true"), ("stickers", "1;5;-5;2;100;720|||3;0;0;0;1;0|"), ("charm", "10;99;-99;0;100000")));
    }

    [Fact]
    public async Task KeepsAgentsToTheirTeam()
    {
        Assert.Equal("That agent is for the other team.", await Refusal(Command(("weapon", "-1"), ("paint", "5036"), ("team", "ct"))));
        Assert.Equal("That agent is for the other team.", await Refusal(Command(("weapon", "-1"), ("paint", "4619"), ("team", "both"))));
        await ReachesTheDatabase(Command(("weapon", "-1"), ("paint", "5036"), ("team", "t")));
        await ReachesTheDatabase(Command(("weapon", "-1"), ("paint", "4619"), ("team", "ct")));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[null]")]
    [InlineData("[{\"weapon\": 7}]")]   // The panel sends text
    public async Task RefusesListsItCantRead(string skins) =>
        Assert.Equal("That list of skins can't be read.", await Refusal(Command(("skins", skins))));

    [Fact]
    public async Task SavesListsOfUpTo300Skins()
    {
        string Skins(int count) => "[" + string.Join(",", Enumerable.Repeat("""{"weapon":"7","paint":"282","team":"t","wear":"0.1","seed":"1"}""", count)) + "]";
        Assert.Equal("That list of skins can't be read.", await Refusal(Command(("skins", Skins(301)))));
        await ReachesTheDatabase(Command(("skins", Skins(300))));
        await ReachesTheDatabase(Command(("skins", Skins(1)), ("replace", "both")));
        Assert.Equal("Choose T, CT or both.", await Refusal(Command(("skins", Skins(1)), ("replace", "all"))));
        // Skins this server doesn't have are left out; a list of only those has nothing to save
        Assert.Equal("That skin isn't offered.", await Refusal(Command(("skins", """[{"weapon":"999","paint":"1","team":"t"}]"""))));
        // One that's out of the limits stops the whole list
        Assert.Equal("Wear goes from 0 to 1.", await Refusal(Command(("skins", """[{"weapon":"7","paint":"282","team":"t","wear":"2","seed":"1"}]"""))));
    }

    // WeaponPaints reads the StatTrak count from the database after a save, so the kills it only has in memory go there first
    [Fact]
    public async Task SavesTheStatTrakKillsSinceThePlayerJoined()
    {
        const string other = "76561198000000001";
        var (weaponPaints, database) = Connected();
        weaponPaints.CountKill(SteamId, 2, 7);
        weaponPaints.CountKill(SteamId, 2, 7);
        weaponPaints.CountKill(SteamId, 3, 507);
        weaponPaints.CountKill(other, 2, 7);
        var kills = weaponPaints.KillsOf(SteamId);
        Assert.Equal(new Dictionary<(int, int), int> { [(2, 7)] = 2, [(3, 507)] = 1 }, kills);

        // Added to the stored count, for this player's skins that count
        var writes = WeaponPaintsData.KillWrites(SteamId, kills);
        Assert.Equal(2, writes.Count);
        Assert.All(writes, write =>
        {
            Assert.StartsWith("UPDATE wp_player_skins SET weapon_stattrak_count = weapon_stattrak_count + @kills WHERE steamid = @steamid ", write.Sql);
            Assert.EndsWith("AND weapon_stattrak = 1 AND weapon_paint_id > 0", write.Sql);
            Assert.Equal(SteamId, write.Parameters["@steamid"]);
        });
        Assert.Equal((2, 7, 2), ((int)writes[0].Parameters["@team"]!, (int)writes[0].Parameters["@weapon"]!, (int)writes[0].Parameters["@kills"]!));

        // A save that fails keeps them for the next one
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => weaponPaints.SaveAsync(database, SteamId, Skin(), cancelled.Token, kills));
        Assert.Equal(kills, weaponPaints.KillsOf(SteamId));

        // Once saved, only the kills made meanwhile are left, so none is added twice
        weaponPaints.CountKill(SteamId, 2, 7);
        weaponPaints.KillsSaved(SteamId, kills);
        Assert.Equal(new Dictionary<(int, int), int> { [(2, 7)] = 1 }, weaponPaints.KillsOf(SteamId));
        Assert.Equal(new Dictionary<(int, int), int> { [(2, 7)] = 1 }, weaponPaints.KillsOf(other));
    }

    // One save every few seconds per player, as WeaponPaints' own !wp
    [Fact]
    public void WaitsBetweenSaves()
    {
        var weaponPaints = new WeaponPaintsData();
        Assert.Null(weaponPaints.Wait(SteamId));
        Assert.Equal("Wait a few seconds before the next change.", weaponPaints.Wait(SteamId));
        Assert.Null(weaponPaints.Wait("76561198000000001"));
    }
}
