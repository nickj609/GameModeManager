This plugin shows its menus (`!game`, `!maps`, `!modes`, `!settings`, `!warmup`, its votes and its section in CS2-SimpleAdmin's menu) and the replies to a player's own chat commands in that player's language. Players pick it with `!lang <code>` or `!game` → Language, from the languages that have a file here; any other language gets the server's. Messages to everyone, like a map change or a vote, are in each player's language too. SourceTV gets the server's language (`ServerLanguage` in CounterStrikeSharp's `core.json`). Map and mode names stay as they are.

There are 13: Chinese (`zh-Hans`), Dutch (`nl`), English (`en`), French (`fr`), German (`de`), Hungarian (`hu`), Latvian (`lv`), Polish (`pl`), Portuguese (`pt-BR`), Russian (`ru`), Spanish (`es`), Turkish (`tr`) and Ukrainian (`uk`).

> [!NOTE]
> Language files can be found in `csgo/addons/counterstrikesharp/plugins/GameModeManager/lang`.

# Change a text
Open the file for your language, change the text after the colon, and restart the server or run `css_plugins reload GameModeManager`. [`en.json`](https://github.com/nickj609/GameModeManager/blob/main/src/GameModeManager/lang/en.json) has every text. A few of them:

```json
{
  "plugin.prefix": "{RED}[GMM]{DEFAULT}",
  "changemap.message": "Admin {LIGHTRED}{0}{DEFAULT} has changed the map to {LIGHTRED}{1}{DEFAULT}.",
  "vote.passed": "Vote {green}passed{default} ({0} yes, {1} no, {2} needed)."
}
```

- `{0}`, `{1}` and so on are filled in by the plugin: keep each one, in any order.
- Words like `{RED}` and `{DEFAULT}` are chat colors. They work in chat only, so a menu row can't have them.
- Menu rows fit 24 characters. The menu cuts longer ones short.
- Installing a new version replaces these files, so keep a copy of yours.

# Add a language
Copy `en.json`, name it after the language's code (like `sv.json`), and translate it. Players can pick it once the file is there. To share it, open a [pull request](https://github.com/nickj609/GameModeManager/blob/main/CONTRIBUTING.md).