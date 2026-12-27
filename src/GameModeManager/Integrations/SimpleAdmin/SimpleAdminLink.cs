// Declare namespace
namespace GameModeManager.Integrations.SimpleAdmin
{
    // Define class
    // CS2-SimpleAdmin's API (SimpleAdminMembers), checked once in its assembly: a member an update changed is logged once and
    // turns off only what needs it (the admin section, or reading its database settings from the API). AdminPanel and
    // SimpleAdminData both use it. Its API's assembly is shared, so it stays the same across reloads of SimpleAdmin; the
    // API object it hands out (its capability) is asked for on each use.
    public static class SimpleAdminLink
    {
        // Define class properties
        private static readonly PluginBinder Binder = new(SimpleAdminMembers.Contract);

        // Define class methods
        // Its members, or null when CS2-SimpleAdmin isn't installed
        public static PluginBinding? Members() => Binder.Binding();

        // Its API (ICS2_SimpleAdminApi), or null when it isn't loaded
        public static object? Api(PluginBinding members)
        {
            return members.Has(SimpleAdminMembers.Capability) ? PluginBinding.Capability(members.Read(SimpleAdminMembers.Capability, null)) : null;
        }

        // Its database's connection string from its API, or null (SimpleAdminData then reads its config file)
        public static string? ConnectionString()
        {
            try
            {
                if (Binder.For(SimpleAdminMembers.Database) is not PluginBinding members || Api(members) is not object api)
                    return null;
                return members.Call(SimpleAdminMembers.ConnectionString, api) as string;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // This server as CS2-SimpleAdmin's database names it ("ip:port" in sa_servers), or null: not known yet (it looks its
        // address up after it loads) or not offered
        public static string? ServerAddress()
        {
            try
            {
                if (Binder.For(SimpleAdminMembers.Origin) is not PluginBinding members || Api(members) is not object api)
                    return null;
                return members.Call(SimpleAdminMembers.ServerAddress, api) is string { Length: > 0 } address ? address : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
