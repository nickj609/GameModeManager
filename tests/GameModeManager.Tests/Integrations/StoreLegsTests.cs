using GameModeManager.Integrations.Store;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameModeManager.Tests.Integrations;

// css_store_hidelegs changes the store's running items, so the next mode has to get every value back as it was
public class StoreLegsTests
{
    [Fact]
    public void PutsEveryValueBack()
    {
        var shown = new Dictionary<string, string> { ["disable_leg"] = "false" };
        var hidden = new Dictionary<string, string> { ["disable_leg"] = "1" };
        var unset = new Dictionary<string, string>();
        var changed = new List<(Dictionary<string, string> Item, string? Value)>();

        // Twice: a mode's settings cfg runs at every map start
        StoreLegs.Hide(new[] { shown, hidden, unset }, changed);
        StoreLegs.Hide(new[] { shown, hidden, unset }, changed);
        Assert.Equal("true", shown["disable_leg"]);
        Assert.Equal("1", hidden["disable_leg"]);
        Assert.Equal("true", unset["disable_leg"]);

        StoreLegs.Show(changed);
        Assert.Equal("false", shown["disable_leg"]);
        Assert.Equal("1", hidden["disable_leg"]);
        Assert.False(unset.ContainsKey("disable_leg"));
        Assert.Empty(changed);
    }

    // The store reloaded in the middle of a map: its new items are hidden too, and every one gets its value back
    [Fact]
    public void HidesTheItemsOfAReloadedStoreToo()
    {
        Dictionary<string, string> before = new() { ["disable_leg"] = "false" }, after = new() { ["disable_leg"] = "false" };
        var changed = new List<(Dictionary<string, string> Item, string? Value)>();
        StoreLegs.Hide(new[] { before }, changed);
        StoreLegs.Hide(new[] { after }, changed);
        Assert.Equal("true", after["disable_leg"]);
        StoreLegs.Show(changed);
        Assert.Equal(("false", "false"), (before["disable_leg"], after["disable_leg"]));
    }

    // What an unload saves for the next load on the same map, with or without the store
    [Fact]
    public void RemembersWhatTheModeSet()
    {
        var legs = new StoreLegs(NullLogger<StoreLegs>.Instance);
        Assert.False(legs.Hidden);
        legs.Hide();
        Assert.True(legs.Hidden);
        legs.Reset();   // Another mode
        Assert.False(legs.Hidden);
    }
}
