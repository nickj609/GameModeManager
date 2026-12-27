# Workshop Addon
Players need a few files for the menus, the vote panel and the admin panel. They get them from a Steam Workshop addon, which MultiAddonManager sends when they join. GameModeManager's own is [3831211166](https://steamcommunity.com/sharedfiles/filedetails/?id=3831211166), and it's already set in `WorkshopAddon`, so most servers have nothing to do here.

This page is for changing how it looks: other colors, icons or map pictures. That takes your own copy, because an addon can't be changed from the server.

## What you can change
These are in GameModeManager's [`addon`](https://github.com/nickj609/GameModeManager/tree/main/addon) folder. The first three are added to the end of the plugins' own styles, so a rule there wins.

| File | Changes |
| --- | --- |
| `menu_theme.css` | The regular menus (`!game`, `!maps`, `!modes`) and the notifications |
| `vote_footer.css` | The vote, nominate and settings panels |
| `admin_theme.css` | The CS2-SimpleAdmin panel (PMM_SimpleAdmin) |
| `images/notify_*.png` | The notifications' icons. Keep the names and sizes |

The orange is `#f5a623`. Search for it in the `.css` files and in `tools/build-menu-addon.ps1`, which sets the menus' accent, and use the same color in each.

The maps' pictures aren't in that folder: you [make them](#make-the-map-pictures) before you build.

Panorama's CSS isn't quite a browser's: many properties are missing or have other names. Change a little at a time, and look at it in the game.

The text and pages of the MOTD and rules window come from [MOTDManager](https://github.com/nickj609/MOTDManager), and need no addon of your own. Its look and banners do: see its Workshop addon guide.

## What you need
- Windows, with CS2 and its **Workshop Tools**: in Steam, right-click Counter-Strike 2, then Properties > DLC, and tick Counter-Strike 2 Workshop Tools.
- These folders beside each other:

  | Folder | For |
  | --- | --- |
  | [GameModeManager](https://github.com/nickj609/GameModeManager) | The theme and the build script |
  | [cs2-modded-bisect-server](https://github.com/nickj609/cs2-modded-bisect-server) | The plugin versions to build for (`plugins.yaml`), the vote panel's texts and the script for the map pictures |
  | [MOTDManager](https://github.com/nickj609/MOTDManager) (optional) | The MOTD and rules pages. Without it, the script builds the addon without them and says so |

- The release zips of [PanoramaMenuManager](https://github.com/RRimmer/PanoramaMenuManagerCS2/releases), [PMM_GG1MapChooser](https://github.com/RRimmer/PMM-GG1MapChooser/releases) and [PMM_SimpleAdmin](https://github.com/RRimmer/PMM_SimpleAdmin/releases) in your Downloads folder, not unpacked. Take the versions your server runs.

## Make the map pictures
CS2 has pictures of its own maps. The ones of Workshop maps come from Steam, and an addon only has those made on the PC that builds it. So do this before your first build, also if you only change a color:

1. Copy `gamemodes_server.txt`, `GameModeManager.json` and `PMM_GG1MapChooser.json` from your server's `csgo` folder over the same files in cs2-modded-bisect-server's `game\csgo`, so the script knows your maps and modes.
2. Open PowerShell in the GameModeManager folder and run:

   ```powershell
   powershell -ExecutionPolicy Bypass -File ..\cs2-modded-bisect-server\bisect\build-menu-images.ps1
   ```

   The pictures go in `%USERPROFILE%\Documents\CS2\addon-images`, where the build finds them. To use your own for a map, replace its file in `maps` there with a PNG of 400 x 225 pixels.
3. Copy `PMM_GG1MapChooser.json` back to your server. The script added the pictures to it, and votes only show the ones it lists.

Do it again when you add maps or modes, then build and upload.

## Build it
Close CS2 and Workshop Tools, open PowerShell in the GameModeManager folder and run:

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-menu-addon.ps1 -AddonName my_menus
```

It makes the addon in CS2's `csgo_addons` folders and compiles it. It uploads nothing, and you can run it again after each change.

| Parameter | Use |
| --- | --- |
| `-AddonName` | The addon's name in Workshop Tools: letters, numbers and `_`. `cs2_modded_menus` when left out |
| `-ZipFolder` | Where the release zips are, if not in Downloads |
| `-AnyVersion` | Takes the newest zips instead of the versions in `plugins.yaml` |
| `-ServerRepo` | Where cs2-modded-bisect-server is, if not beside GameModeManager |
| `-MotdRepo` | Where MOTDManager is, if not beside GameModeManager |
| `-BannerFolder` | Your own banners for MOTDManager's pages: `<name>.png`, 1624 x 290. MOTDManager's `addon/banners` when left out |
| `-CS2Path` | CS2's folder, if the script doesn't find it |

If it says that a plugin's file "has changed", that zip is a version the theme wasn't made for. Use the version in `plugins.yaml`.

## Upload it
1. In Steam, start CS2 with **Launch Counter-Strike 2 Workshop Tools** and open your addon.
2. Upload it with the tools' Workshop upload. The first time makes a new item, and later uploads update it.
3. On the item's Steam page, set the visibility to Unlisted or Public. Players can't download a private one.
4. Copy the ID, the number at the end of the page's address.

The map previews and the plugins' files belong to their authors, so credit them on the item's page.

## Use it on your server
1. Put your ID in `WorkshopAddon` in `GameModeManager.json`, **instead of** `3831211166`. With both, two addons replace the same files, and you can't be sure which one players get:

   ```json
   { "WorkshopAddon": "1234567890" }
   ```

2. GameModeManager adds that ID to MultiAddonManager at each map start. If you list addons yourself, in `mm_extra_addons` in `cfg/multiaddonmanager/multiaddonmanager.cfg`, put yours there and take `3831211166` out.
3. Restart the server. Players get the addon when they join, and a new version of it when they join again.

Your copy doesn't update itself. After an update of PanoramaMenuManager, PMM_GG1MapChooser, PMM_SimpleAdmin or MOTDManager, build and upload it again.
