# Route Planner

<p align="center">
  <img src="assets/readme/hero.webp" width="100%" alt="The Route Planner title, and a map legend with 1 rest and 1 merchant picked. Red pen draws the route, looping two rooms.">
</p>

A Slay the Spire 2 mod that shows every route with the rooms you want. It draws your chosen route on the map, and stamps your own pictures there too.

Ask the map's legend for three rest sites and no elites, and the routes that have them light up. The mod counts and shows routes. You choose which one to take.

It's built to work when you are the only player in the party who has it.

> **Beta.** [Install the mod](#install) to try it. Reports of anything odd are welcome in the [issues](https://github.com/HaydenReeve/sts2-route-planner/issues).

## Pick your rooms

Each room type except Treasure has a row of numbers under it in the legend, and each number is a count that some route ahead still has.

<img src="assets/readme/legend.webp" width="280" alt="The legend, with a row of numbers under each room type except Treasure. The 2 under Rest and the 1 under Elite are picked, and 4 of 47 routes fit.">

| You do | The map shows |
| --- | --- |
| Point at a number | A preview of the routes that have it |
| Click a number | Only the routes with exactly that many of that room |
| Click a later room | Only the routes through that room, with a solid ring around it |
| Click a tag on a side path | The routes that leave there, with the rest sites and elites on the tag |
| Click **Undo** or **Clear** | Your picks as they were before the last change, or no picks |

The line under **Legend** counts the routes, such as "12 of 95 routes fit". A grey number is one that no route fits with your other picks.

Tags appear once you pick something. Each one marks a side path with fewer elites.

Until you pick a number of elites, elite rooms on the lit routes glow red. Red lines lead to the ones that you can't avoid, and **Last way off** marks the last side path before them.

## Use a controller

A controller reaches the numbers, the buttons, and the later rooms.

- **Legend:** press the button beside the word **Legend**, which is **Y** on a Steam Deck. It also leads back to the map.
- **Numbers and buttons:** move to a number to preview its routes, and press **A** to pick it. **A** also presses the buttons under the numbers.
- **Stickers:** go right from the map's pen buttons to the sticker button, and press **A**.
- **Later rooms:** push the right stick up on the map. A gold ring goes round a later room, and the map previews the routes through it that fit your picks. If none do, the lit routes stay as they are.
- **Moving the ring:** up and down follow the lines, and try rooms that fit your picks first. Left and right move along the row. **A** keeps the room or lets it go.
- **Putting the ring away:** use the left stick or the D-pad, or push down from the lowest later room. **A** then works as usual.

<img src="assets/readme/ring.webp" width="640" alt="A gold ring around a later room on the map, with the select button's picture on it. The routes through that room are lit.">

## Draw the route

Once your picks leave two splits or fewer, press **Draw** and your map pen draws your plan. It circles each room you've settled on, and puts a loose loop around each part that is still open.

The lit routes, the rings around the rooms you clicked, and the tags then leave the map until you change a pick. Your drawing stays, and pointing at another number still previews its routes.

<img src="assets/readme/draw.webp" width="640" alt="A route drawn on the map in red pen, beside the legend. Settled rooms have a circle, and a loop goes round each of two open parts.">

In a party, your friends should see normal pen lines in your colour, without having the mod.

Change your picks and press the button again. The mod rubs out the old lines ahead of you that no longer fit, then draws the new ones. When more than two splits are left, such as after **Clear**, the button says **Erase**. It then only removes the old lines.

The eraser follows only the lines that the mod drew. Where the eraser cuts across one of your own marks, the pen redraws that mark at once.

## Move on without a click

While **Auto** is on in the legend and only one line leads on, the mod enters the next room the moment you could click it yourself. It also follows your picks through a fork once only one route fits them.

Auto is off each time the game starts. You still move yourself when:

- You opened the map from the top bar. Press **Skip** or **Proceed** when you're done with the room, even if you leave rewards behind.
- The next step would use free travel.
- You're at a fork, the last move put one of your picks out of reach, and you haven't changed a pick or turned Auto on since.
- You're at a fork in a party, you voted for another room by hand, and you haven't turned Auto on since.

Auto waits while the sticker tray is open, a sticker is in hand, or your map pen or eraser is out, and moves once you put them away.

In a party, Auto casts your normal vote for the next room, and pings it once if others still have to vote.

## Stamp stickers

The button beside the map's pen buttons opens a tray of your own pictures. The mod draws the one you pick with your map pen, in your colour.

<img src="assets/readme/stickers.webp" width="800" alt="The sticker tray with a cat, a ghost, a knight, a sword, and a mug as line drawings. Four of them are stamped on the map in red pen.">

- **Add a picture:** copy it, open the map, and press **Ctrl+V**. The **Paste** tile in the tray does the same. The tray keeps the picture for next time. It also shows the PNG, JPG, WebP, and BMP files that you put in `route-planner/stickers`, in the game's user data folder. On Windows, that folder is `%APPDATA%\SlayTheSpire2`.
- **Place it:** a click stamps the picture, and a right-click cancels. Drag to scroll the map, and turn the wheel to change the size. **Ctrl** and the wheel change the detail, **Shift** and the wheel turn it, and **A** flips it.
- **Place it with a controller:** move it with the left stick or the D-pad, change its size with the right stick, and press **A** to stamp it. The right stick's left and right turn it, and the left trigger flips it.
- **Turn or flip it with only a keyboard:** **D** turns it, and **A** flips it. These are the game's discard pile and draw pile keys, so they follow your settings. The hint on the map shows the current ones.
- **Rub it out:** **Rub out last sticker** removes the last one. The pen then redraws any other mark of yours that the eraser cut.
- **Remove a picture:** press **Remove** in the tray, then pick the picture. It moves to `route-planner/removed`, beside the `stickers` folder, so you can get it back.

The number beside the picture says how long the pen takes to draw it. Pictures with clear edges and few shades make better stickers than photos. Icons and cartoon characters are good examples.

In a party, your friends should see a sticker as normal pen lines, without having the mod.

## Co-op

The mod is built to work when you are the only player in the party who has it.

Its manifest sets `affects_gameplay` to `false`. The mod sends only what you could do by hand: pen lines, and the vote and ping from **Auto**. A sticker goes out as pen lines too, and the picture itself stays on your PC.

## Languages

The mod's own text follows the game's language, in every language the game offers.

AI wrote the translations. Corrections to the files in `src/RoutePlanner/Localization/` are welcome.

## Limits

The planner works from the map alone, so it can't know what happens inside a room.

- An **Unknown** room counts only as Unknown, whatever it turns into.
- A controller can't pick a tag.
- The ring needs a controller, because the game's keyboard-only mode has no keys for the right stick.
- Controller support has only been tested with simulated button presses. It still needs a test on a real controller or a Steam Deck.
- The game's keyboard-only mode can place a sticker, but it can't change its size.
- With more than 5,000 routes ahead, the legend says "Too many routes to count".
- A pen line can go missing on a friend's screen, or an old one can stay there, when the connection drops a message. Rubbing out a long route or a detailed sticker sends many messages at once.
- If you erase part of a sticker or a drawn route by hand, a short piece can stay when the mod rubs out the rest. The game's own eraser removes it.
- The mod forgets which lines it drew when you restart the game or reload the run, so it can't rub them out. That includes stickers. The game's own button for clearing drawings still removes them.
- After an error, the planner switches itself off until you restart the game. The game's own map keeps working.

## Install

You need Slay the Spire 2, version 0.115.0 or later. If yours is older, switch the game to its public beta on Steam.

1. Download `RoutePlanner-vX.Y.Z.zip` from the newest [release](https://github.com/HaydenReeve/sts2-route-planner/releases). The file that ends in `-workshop.zip` is for the Steam Workshop upload.
2. Unzip it into the `mods` folder inside your game folder, so that `mods/RoutePlanner` holds `RoutePlanner.dll` and `RoutePlanner.json`. Make the `mods` folder if it isn't there.
3. Turn mods on in the game.

The game uses a separate `modded` save profile when a mod loads. The first time, it copies your progress there. After that, progress in one doesn't show in the other. [Cosmetic Vanilla Saves](https://github.com/HaydenReeve/sts2-cosmetic-vanilla-saves) keeps you on your vanilla profile while every loaded mod is cosmetic.

## Install from source

You also need the .NET 9 SDK or later.

1. Copy `Directory.Build.user.props.example` to `Directory.Build.user.props`.
2. Set `Sts2GameDir` to your game folder.
3. Run `dotnet build src/RoutePlanner`, which copies the mod into the game's `mods` folder. If the game folder is wrong, the build skips the copy without an error.
4. Turn mods on in the game.

## Layout

The route counting sits apart from the code that touches the game, so tests can run without it.

- `src/` holds the mod: route counting in `Routes/`; line placement, tag placement, and focus order in `Layout/`; turning a picture into pen lines in `Stickers/`; and the map screen in `Display/`.
- `src/RoutePlanner/Localization/` holds the mod's text in each language.
- `tests/` holds the unit tests.
- `assets/readme/` holds the README art.
- `assets/workshop/` holds the Steam Workshop text, image, and gallery.
- `scripts/` holds the Steam Workshop upload script.
- `.config/` holds the local .NET tool manifest.
- `.githooks/` holds the leak guard that checks commits and pushes.
- `.github/` holds the workflows, shared check versions, and Dependabot settings.
- `artifacts/` receives build output and stays out of git.

## Building and testing

The build compiles against reference assemblies from NuGet, so it works without the game.

- `dotnet build` puts the mod's files in `artifacts/mod/RoutePlanner/`.
- `dotnet build -c Release` also assembles the Steam Workshop upload in `artifacts/workshop/`. It stops when an image there is 1 MB or larger, because Steam refuses those.
- `dotnet test` runs the unit tests. They check the counting, the ring's moves, and the tag placement on real act maps. They also check the line drawing, the stickers, what the eraser touches, and the focus order. They don't need the game. One test checks the mod against the first three of Mega Crit's [Workshop rules](https://megacrit.com/sts2-mod-rules/).

## Code quality

The code quality workflow runs the shared check in [`HaydenReeve/.github`](https://github.com/HaydenReeve/.github) on pull requests that change code, build files, or workflows.

The check fails a pull request that introduces an error or a warning, makes a tidy file untidy, or doesn't build. A file is untidy when `jb cleanupcode` would change it. Older findings don't block, unless the pull request edits the code they point at.

To run the tools locally, install the .NET 9 SDK for the build and the .NET 10 SDK for the JetBrains tools.

1. `dotnet tool restore`
2. `dotnet build --no-incremental` lists the compiler warnings.
3. `dotnet jb inspectcode RoutePlanner.sln --no-build --severity=WARNING --output=artifacts/inspection.sarif --disable-settings-layers="GlobalAll;GlobalPerProduct"` writes the inspection warnings to a report.
4. `dotnet jb cleanupcode RoutePlanner.sln --no-build --profile="Custom: Full Cleanup" --disable-settings-layers="GlobalAll;GlobalPerProduct"` cleans up the code. Commit your own changes first.

## Contributing

A leak guard blocks commits and pushes that contain personal or machine-specific data. Set it up once in each clone with the [hooks README](.githooks/README.md).

The shared checks read every pull request. A leak, a failing unit test, or new text that breaks the prose rules blocks the merge.

## Releasing

A version tag starts the release workflow, and you upload the release to the Steam Workshop from your own PC.

1. Open a pull request that sets `version` in `src/RoutePlanner/RoutePlanner.json`. In the same pull request, write the Steam change note in the `changeNote` field of `assets/workshop/workshop.json`, and include `vX.Y.Z` in it. Squash-merge the pull request.
2. Tag that commit `vX.Y.Z`.
3. Push the tag. The workflow builds the mod and creates a draft GitHub release.
4. Review the draft's notes.
5. Publish the release.
6. With Steam running and signed in, and the GitHub CLI signed in too, set `STS2_MOD_UPLOADER_DIR` to the folder that contains Mega Crit's `ModUploader.exe`. Then run the upload script from PowerShell 7.

```powershell
./scripts/Publish-Workshop.ps1 -Tag vX.Y.Z
```

Use `-FirstUpload` once to create the private Workshop item and write its ID to `assets/workshop/mod_id.txt`. Commit that file before the next release.

For a dry run, start the release workflow by hand from the Actions tab. It builds both packages, and leaves tags and releases alone.

## Licence

The mod uses the GNU Affero General Public License, version 3 only (`AGPL-3.0-only`). See [LICENSE](LICENSE).

Route Planner is an unofficial fan mod. Mega Crit doesn't endorse or support it. Mega Crit owns the game art in the images under `assets/`, and the AGPL-3.0 licence doesn't cover that art.
