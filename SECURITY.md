# Security Policy
GameModeManager security policy guidelines. 

## Supported Versions
Security fixes go into the next release. GameModeManager follows [Semantic Versioning](https://semver.org), so moving to the latest 2.x release keeps your settings working (see [Upgrading](https://github.com/nickj609/GameModeManager/wiki/Upgrading)).

| Version | Supported |
| ------- | --------- |
| The latest release | Yes |
| Older 2.x releases | No: update to the latest release |
| 1.x | No |

> [!IMPORTANT]
> Fixes aren't backported to older releases. If you run an older version, update to the latest release before reporting an issue.

## Reporting a Vulnerability
We encourage responsible disclosure of security vulnerabilities. If you believe you have found a vulnerability in the GameModeManager plugin, please [submit a vulnerability report!](https://github.com/nickj609/GameModeManager/security/advisories/new)
> [!NOTE]
> - We will acknowledge your report within 72 hours.
> - We do not offer rewards for vulnerability reports or fixes. 
> - Once a fix is available, we will publicly announce the vulnerability and the corresponding patch version.

We appreciate your help in keeping GameModeManager secure!

## Web panel
The optional [web panel](https://github.com/nickj609/GameModeManager-WebPanel) is a separate program. With `Panel.Enabled` on, this server connects out to it and does what it asks. Report issues in the panel itself through [its own security page](https://github.com/nickj609/GameModeManager-WebPanel/security).

- **The panel is an admin on this server.** Whoever has the panel's admin rights for this server can change its map, mode and settings, kick, ban and mute players, add and remove admins and load or unload plugins, and with `Panel.Console` on, run console commands. Connect only to a panel you run, and give its admin rights only to people you'd make admins on the server.
- **The server token is this server's password to the panel.** With it, anyone can connect to the panel as this server: show false data on its pages, add players and chat to the history the panel shares across servers, and get the commands the panel sends to this server. Treat it like an RCON password: never in git, chat or a screenshot.
- **Where it is:** `panel-secrets.json`, next to `GameModeManager.json` in `addons/counterstrikesharp/configs/plugins/GameModeManager/` (or the file `Panel.SecretsFile` names). It also holds the Cloudflare Access service token, when you use one. Keep it out of `GameModeManager.json`, which server repos often keep in git. GameModeManager never logs it, and sends it only to `Panel.Url`: over `wss://`, or plain `ws://` to an address on your own network.
- **Changing it:** make a new token on the panel with `gmmpanel token new <server>`, or under **Site settings → Servers**. It replaces the old one, which can't connect any more. Put the new one in `panel-secrets.json` and restart the server (or reload GameModeManager): it's read when GameModeManager loads. Do this when a token may have leaked, when someone who could read the server's files leaves, and when you change hosts.

### Additional Information
> [!CAUTION]
> This plugin is intended for use on Counter-Strike 2 servers, which are inherently insecure environments. It is important to take additional security measures to protect your server, such as keeping the server software up to date and using strong passwords.
We recommend using a reputable hosting provider that offers security features such as firewalls and intrusion detection systems.
By following these guidelines, you can help to ensure the security of your Counter-Strike 2 server and your players.
