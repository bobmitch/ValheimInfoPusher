# ValheimInfoPusher — the Valheim mod

A BepInEx plugin that reports player telemetry to the ValheimRelay WebSocket
relay and draws back what the web map sends. [PLAN.md](PLAN.md) is the design
brief; **[§12](PLAN.md#12-addendum--gaps-found-while-implementing) records what
implementing it turned up**, and is the first thing to read after the plan.

## Status

| Milestone | State |
|---|---|
| M0 — spikes | **(a) answered: yes**, in-game. (b) still open — needs a dedicated server |
| M1 — `Core` and its tests | **Done.** 456 tests, no game required |
| M2 — single player, outbound | **Done.** Loads, starts a session in-game, and positions show up on the live web map |
| M3 — multiplayer, zero typing | Code complete; patches apply on the current game build. Never run with a second player |
| M4 — inbound markers and pings | **Done.** Pings and markers from the live map arrive in-game. The first ping landed on `Minimap.ShowPointOnMap`, which opens the large map and pings nothing; it goes through `Minimap.AddPing` instead |
| M4b — outbound ping capture | **Done.** A ping made in game shows up on the live map, closing §3.3's other direction. See below |
| M5 — resilience | **Done in `Core`.** Reconnect and reclaim unverified in-game |
| M6 — packaging | **Done.** `build.ps1 -Package` assembles the Thunderstore zip. Releases are published there; [`packaging/CHANGELOG.md`](packaging/CHANGELOG.md) lists them |
| §3.7 — fog of war | **Code complete, never run in a game.** Opt-in (`ShareMyFog`, off by default). See below |
| §3.8 — jotun invasions | **Mod side code complete, never run in a game.** The web map does not draw them yet; see [`INVASIONS_PLAN.md`](INVASIONS_PLAN.md) |

**The web map is live** at `https://bobmitch.com/valheim`, built in its own
repository. Positions, markers and pings in both directions work end to end
against it. Fog of war
(§3.7) is not yet confirmed against it; its section below says what it has been
tested against instead.

## Achievements (Valheim 1.0)

Valheim 1.0 counts a modded game as a cheated one: `Achievements.IsCheatedAtAll`
answers true whenever `Game.isModded` is set, and every achievement stat write
goes through `Achievements.CanGetAchievements`, which refuses while it does.
BepInEx's chainloader sets that flag itself on every launch, so the loader
alone switches achievements off. Players have been fixing this with a separate
mod (IsModded, AchievementEnabler, ModdedWithAchievements). With
[`KeepAchievementsPatch`](src/ValheimRelay.Plugin/Patches/AchievementPatches.cs),
this mod no longer needs one.

It is deliberately narrow. A transpiler swaps the one `ldsfld Game::isModded` in
`IsCheatedAtAll` for a call that answers false while `KeepAchievements` is on.
Every other rule in that method is still the game's own: devcommands on the
character, cheat world modifiers and cheated items all still block
achievements.

**Why not flip the flag, as the standalone mods do?** Clearing `Game.isModded`
in a prefix and restoring it in a postfix writes a flag Iron Gate asked mods to
set for support triage. It also does not compose. Harmony runs postfixes in
prefix order, not in reverse, so with two such mods the second restore puts back
the `false` the first one wrote, and the game is left believing it is unmodded.
The transpiler never writes the flag, so the main menu still says "modded". It
is harmless alongside any of those mods: IsModded reaches the same answer, and
AchievementEnabler replaces the method's result outright.

It fails soft like the chat patches. `Achievements` is looked up by name in the
game's assembly, so a dedicated server on a pre-1.0 build skips the patch
instead of losing `PatchAll`. A build whose `IsCheatedAtAll` no longer reads
the flag gets one warning and an untouched method. The setting is read on
every call, so turning it off takes effect without a restart.

**Not verified in a game.** Nothing in CI compiles the plugin. The patch was
compiled out of band, together with the real `Config.cs`, against stub game
types that copy the published decompile of `IsCheatedAtAll`, using the same
HarmonyX version, and run under Mono. That run covered the vanilla rules, the
live toggle, both kinds of coexisting mod, and the flag-flip ordering claim
above. The first in-game check: look for the `achievements:` line in
`LogOutput.log`, which says the patch applied, then earn an early achievement on
a fresh character and watch for the Steam toast.

## Ping capture (§3.3, outbound)

A ping made in game is forwarded to the room, so it appears on every browser
watching. It is observed on `Chat.OnNewChatMessage` filtered to
`Talker.Type.Ping` — §4.4's hook — because a ping is not a method of its own:
the marker, the sound and the world text are all what that handler does with a
ping message. The patch never consumes the line, so the game draws the ping
exactly as it always did.

**Three things make one ping stay one ping, and they are three different
problems:**

- **The mod's own render would loop.** `GameBridge.ShowPing` draws an *inbound*
  ping by calling `Chat.OnNewChatMessage` locally — the very method the capture
  patch hooks. Left alone, every ping from a browser would be forwarded straight
  back, fanned out to the peer mods by §3.3, rendered and re-forwarded by each.
  `GameBridge.IsRenderingPing` is set across that call and is the patch's first
  test. The two ends also share one method lookup, so they cannot resolve
  different `OnNewChatMessage` overloads and leave the guard watching the wrong
  one.
- **Every modded client would forward the same ping.** Valheim broadcasts a ping
  to everyone itself, so N mods would put N copies on the wire and the map would
  draw N rings. Only the local player's own ping is forwarded, compared on
  `ZNet.GetUID`. When that comparison cannot be made the ping IS forwarded and a
  warning is logged once — a coincident duplicate ring is invisible, whereas a
  feature that silently does nothing is not.
- **Peer mods would draw it twice.** §3.3 fans a mod's ping out to the other
  mods, which have all just seen it natively. `PingEcho` (in `Core`, and tested)
  swallows exactly one relayed copy per ping observed in game. It consumes the
  match rather than muting a window, so a browser deliberately pinging where
  somebody just pinged still gets through.

`ShareMyPings` (Privacy, default on) turns forwarding off. It is deliberately
separate from `ShareMyPosition`: a ping is something the player chose to do.
A client with it off still records what it sees, because the duplicate it needs
to suppress is somebody else's.

The inbound half has its own switch. `AcceptMapPings` (Privacy, default on)
mirrors `AcceptMapMarkers`, and `StreamerMode` overrides both without changing
them — one switch for a code that is going out to people the player does not
know. `PluginConfig.AcceptsMapPings` and `AcceptsMapMarkers` are where the
override is applied, so it lives in two places rather than at every call site.
Blocking inbound pings is deliberately blunt: `ping` carries no origin (§3.3),
so a browser's cannot be told from a peer mod's on the wire. It costs the player
nothing, because a peer's ping is already delivered by Valheim itself and the
relayed copy is exactly what `PingEcho` was written to swallow.

**Verified in a game:** a ping made in game shows up on the live map, which
means the patch applies, the argument reader works on this build, and the
local-player check recognises the player's own ping. **Not yet verified:** the
multiplayer half. The one-copy-per-ping filter and `PingEcho`'s duplicate
suppression only matter with a second modded player, and that has not been run.
`PingEcho` and the session's send gate are covered by the `Core` suite.

The relay at `wss://valheimrelay.bobmitch.com/ws` **is up**, and the handshake
contract is confirmed against it rather than only against the fixture: `role=mod`
with no code creates a session and returns a welcome, and an unknown `code=`
closes 4004 as §1.4 requires. So a fresh install needs no config edits (§11.2),
and the link Shift+F8 copies opens the live map (§11.3).

## Fog of war (§3.7)

With `ShareMyFog` on, the web map can show what this player has explored and
watch it grow. [PLAN.md §3.7](PLAN.md#37-fog-of-war--fog-and-request_fog) is
the wire contract; this is what the mod does with it.

- **The map asks; the mod answers.** A `request_fog` gets a snapshot of every
  explored 128 × 128-cell tile, nearest the player first and at most one frame
  per 100 ms. After that, changed tiles go out every `FogInterval` (20 s).
  Nothing goes out on connect.
- **Fog never delays anything else.** It is sent only when markers, pings and
  position have all gone.
- **Change detection runs off position, not off a patch.** The game reveals a
  circle around the player, so each position marks the tiles under that circle,
  and a tile identical to what was last sent is skipped. A five-minute sweep
  catches exploration away from the player. No game method is patched for this.
- **Privacy:** off by default, because fog is history: everywhere the character
  has been in this world. It shares only the player's own exploration.
  `ShareMyPosition` off turns it off too, since the moving edge of the fog gives
  position away. Turning it off stops sending at once and tells the map in a new
  `hello`.
- **Fails soft.** The four `Minimap` fields are looked up by name. If one has
  moved, fog is not shared and one warning is logged; nothing else is affected.
- **Both game containers.** Valheim 0.221 keeps `m_explored` as a `bool[]` and
  1.0 as a `System.Collections.BitArray` (same size, same `y · size + x`
  order). `ExploredCells` reads either in place, without copying. The first
  in-game run on 1.0.7 is how this was found: the plugin required `bool[]`,
  logged `Minimap.m_explored is not a bool[] on this build`, and never put
  `fog` in its hello, so the map said nobody was sharing.

**Not verified in a game.** The encoder is checked against a reference decoder,
and the scheduling against the session suite. The plugin's field reads were
compiled and run against a stub `Minimap`, not the real one. The first in-game
check: turn on `ShareMyFog`, look for the absence of a `fog of war cannot be
shared` warning, and have a map send `request_fog`.

### What running it in Valheim has now shown

Loaded through BepInEx on a real install, single player. From `LogOutput.log`:
the plugin loads, `PatchAll` applies cleanly, the routed RPC registers, and a
session starts with a code — `map code ########`, [`RelaySession`
§SessionStarted](src/ValheimRelay.Core/Session/RelaySession.cs). (Redacted: a
live code is a credential, per the privacy note in `packaging/README.md`.)

Reaching that line means a `wss://` socket opened from Valheim's Mono runtime
with TLS working, and that the relay's `welcome` frame parsed. Absent from the
log is any "stayed dormant" line or the `Chat.OnNewChatMessage was not found`
warning, so the chat signature §4.3 warns is version-volatile **matches this
game build**.

The **panel and its QR are now confirmed in game.** The panel opens over the
minimap and draws the symbol, and a phone reads it off the screen: the whole §7
path — `QrCode.Encode`, the `QrTexture` pixels, their orientation, and 160px
being big enough to scan at arm's length — holds on the real thing and not only
against the goldens and a desktop scanner. The symbol carries the link the
panel copied, which now opens the live map.

Still unverified in-game, in rough order of risk: that the connection survives
past the ping interval; that reconnect and code reclaim work across a restart
(§5.3); that a second player joins without typing (§5.1); and every inbound
path, which needs the map.

### The two M0 spikes

**(a) Can a `wss://` WebSocket be opened from inside Valheim's runtime, kept
alive past 60 s, and answer control pings? Opening it: answered, yes.**
`ClientWebSocket` turns out to be in the netstandard2.0 surface, so
[`ClientWebSocketTransport`](src/ValheimRelay.Core/Session/ClientWebSocketTransport.cs)
needs no bundled library and no package reference at all — the best possible
outcome for §4.4. It is verified end-to-end on .NET 8 including past the ping
interval, and now verified to connect and complete a session handshake from
Valheim's Mono build over TLS. **The longevity half is not confirmed there
yet**: nobody has watched a Mono-side session outlive the ping interval.

**(b) Does a vanilla dedicated server forward an unknown routed RPC?** Still
unanswered; it needs a dedicated server. The mod degrades rather than depending
on it: it tries the RPC, and if no peer answers within the discovery window it
switches to the chat channel automatically — and that chat patch is now known to
attach on the current build.

## Layout

```
src/ValheimRelay.Core/      pure C#, zero Unity and zero game references
src/ValheimRelay.Plugin/    the BepInEx plugin — needs a Valheim install to build
tests/ValheimRelay.Core.Tests/
tools/devrelay/             a development relay fixture + the stub map client
packaging/                  Thunderstore manifest, icon, README, changelog
```

## Building

`Core` and its tests build and run anywhere:

```sh
dotnet test ValheimRelay.sln
```

The plugin needs the game's assemblies and is deliberately **not** in the
solution, so that CI and a fresh clone work without it:

```sh
export VALHEIM_INSTALL="$HOME/.steam/steam/steamapps/common/Valheim"
dotnet build src/ValheimRelay.Plugin -c Release
```

Game DLLs are never committed.

Restore pulls `BepInEx.Core` and `BepInEx.PluginInfoProps` from BepInEx's own
feed, which `NuGet.config` declares — they are not on nuget.org, and without
that file the plugin fails to restore with `NU1101`.

### On Windows

`build.ps1` does the whole thing: checks the toolchain, finds the Steam library
Valheim actually lives in, builds, and optionally installs the result into
`BepInEx/plugins`.

```powershell
winget install --id Microsoft.DotNet.SDK.8 -e   # once, then reopen the shell
.\build.ps1 -Deploy
```

- `-Clean` after a game update — the publicized copy of `assembly_valheim` is
  cached under `obj/` and is otherwise reused against the new version.
- `-ValheimInstall <path>` if the search misses it.
- `-PluginsDir <path>` to install into an r2modman profile rather than the
  Steam folder.
- `-Package` to build the Thunderstore zip.

BepInEx still has to be installed in the game itself (Thunderstore:
`denikson-BepInExPack_Valheim`); the script warns if it is missing rather than
leaving you with a plugin that silently never loads.

## Packaging for Thunderstore

```powershell
.\build.ps1 -Package
```

That writes `dist/ValheimRelay-<version>.zip`, ready to upload at
[thunderstore.io/c/valheim/create](https://thunderstore.io/c/valheim/create/):
`manifest.json`, `icon.png`, `README.md` and `CHANGELOG.md` at the root, with
the two assemblies under `plugins/`.

It has to happen on a machine with Valheim installed, and so cannot be a CI job:
the plugin only compiles against the game's own assemblies, which are never
committed or redistributed.

Before packaging it checks the two things Thunderstore only tells you about
after a failed upload — that the icon is exactly 256x256, and that the three
required files are present — plus one it would never tell you about at all: that
`manifest.json`, the csproj `<Version>` and `Plugin.PluginVersion` still agree.
Bump all three together.

`packaging/icon.png` is generated by `packaging/make-icon.py`, kept in the repo
so the icon can be edited rather than being an unexplained binary. It needs
nothing but a Python interpreter:

```sh
python3 packaging/make-icon.py
```

## Running it locally

The relay this mod talks to is **not in this repository** — see
[§12.9](PLAN.md#129-the-relay-is-not-in-this-repository). `tools/devrelay` is a
stand-in implementing the §1 contract so there is something to develop against:

```sh
cd tools/devrelay
go run ./cmd/devrelay                    # ws://localhost:8080/ws
go run ./cmd/stubmap -code K7MQ2XR4      # watch a session as the map would
```

Point `RelayUrl` at `ws://localhost:8080/ws` and the plugin will connect to it.

`stubmap` points at whatever relay you give it, but **it cannot talk to the
hosted relay**: it asks for `role=map` and the deployed relay names that role
`web`, so the handshake is refused before it upgrades. Against the fixture it is
the quickest way to watch a session.

To check the hosted relay instead, ask it directly for the two things the mod
does — create, then rejoin:

```sh
# create: expect 101, then a welcome frame
curl -isS -H "Connection: Upgrade" -H "Upgrade: websocket" \
  -H "Sec-WebSocket-Version: 13" -H "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==" \
  "https://valheimrelay.bobmitch.com/ws?role=mod"

# rejoin an unknown code: expect 101, then close 4004
curl -isS -H "Connection: Upgrade" -H "Upgrade: websocket" \
  -H "Sec-WebSocket-Version: 13" -H "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==" \
  "https://valheimrelay.bobmitch.com/ws?role=mod&code=AAAAAAAA"
```

The integration tests do not touch the hosted relay. Each one starts its own
`tools/devrelay` on `127.0.0.1` and drives the real session over a real socket
against that, so they need the Go toolchain and skip themselves without it.

## What is worth reviewing first

- [`RelaySession`](src/ValheimRelay.Core/Session/RelaySession.cs) — the state
  machine, and where most of the design decisions live.
- [`CodeArbiter`](src/ValheimRelay.Core/Election/CodeArbiter.cs) — the tiebreak,
  and the two cases §5.1's rule alone gets wrong.
- [PLAN.md §12](PLAN.md#12-addendum--gaps-found-while-implementing) — the gaps.
