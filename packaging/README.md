# ValheimRelay

A live web map of your Valheim world. Load a world, a code appears in-game,
paste it into the map, and everyone shows up moving in real time.

## How it works

- Install the mod, load a world, and a code appears in chat and in the panel.
- **Other modded players in that world join automatically.** Nobody types
  anything — the code travels over the game's own network.
- Press **Shift+F8**. The map link is already on your clipboard — paste it into a
  browser. Or point your phone at the QR code in the panel, which opens the same
  link without typing anything. Or read the code aloud; it is deliberately made
  of characters that do not sound alike over voice chat.
- A crash, a restart, or an alt-tab resumes the same session and the same code.

Press **Shift+F8** for the panel: the code, connection state, player count, a copy
button, and a QR code of the map link. Opening it copies the link for you, so
the button is there for when you have copied something else since. The key is
rebindable in the config, and the Shift requirement can be turned off there too.
F8 with Shift was picked because neither half is a stock Valheim bind.

The QR is generated inside the game — the code never goes to a QR service, for
the same reason it rides in the link's `#fragment`: anyone holding it can watch
everyone in the session move. Worth remembering before leaving the panel open on
stream, since a camera reads the square rather faster than a person reads the
code.

## Do other players need the mod?

Only players who want to appear on the map. The mod is safe to run with unmodded
players present, and it does not change anything they can see.

**Whether the dedicated server needs it is not settled yet.** The mod tries a
custom network message first and falls back to the chat channel automatically if
the server does not forward it, so it works either way — but on the fallback path
unmodded players in the world will see one short `[vrelay]` line when the code is
shared. This note will be replaced with a definite answer once it is measured on
a vanilla server.

## Achievements still work

Valheim switches Steam achievements off for any modded game, and BepInEx marks
every game as modded, so normally installing any mod at all costs you your
achievements. This mod lifts that one rule. **You do not need a separate
achievements mod**, and having one installed as well does no harm.

It removes only the "modded" rule. Using devcommands on a character, playing a
world with cheat modifiers, or carrying spawned items still switches
achievements off, exactly as in an unmodded game. The main menu still shows
that the game is modded.

`KeepAchievements = false` gives the game its own rule back. So does
`Enabled = false`, which turns the whole mod off.

## Privacy — worth thirty seconds

**The code is the credential.** Anyone holding it can watch every player in the
session move, live, for as long as the session lasts. Treat it like a share link,
not like a room name. Don't post it anywhere public unless you mean to.

The copy button gives you `https://bobmitch.com/valheim?seed=YOURSEED#YOURCODE`.
The part after the `#` is never sent to the web server, so your code stays out of
its logs — but it is still in the link, so anyone you send the link to can watch
your session.

Your world's seed is in the link too, before the `#`, which does mean the map's
server sees it. That is on purpose: it is what lets the map draw your world's
terrain before it has connected to anything. A seed names a world, not a player —
it is the same string anyone can read on your world-select screen, it grants no
access to your session, and it is not tied to your account.

What the mod sends: your display name, your position, your heading, your biome,
and (if `ShareHealth` is on) your health. What it does not send: your Steam ID or
any other account identifier. The identifier the map sees is a random,
per-install value that cannot be traced back to your account.

`ShareMyPosition = false` keeps you in the session and still shows you everyone
else — you just do not appear on the map yourself. It is not all-or-nothing.

**Fog of war is off unless you turn it on.** `ShareMyFog = true` lets the map show
what you have explored, filling in as you go. Think before turning it on: unlike
your position, it shows history — everywhere you have been in this world,
including where your base is, from long before this session. It only ever sends
your own exploration, never anyone else's. It also works in No Map worlds, so
viewers see a map you are playing without. It stays off while
`ShareMyPosition` is off, because the edge of the fog moving would give your
position away anyway.

**Jotun invasions are shared** so the map can show the same circles your in-game
map does. They are places in the world, not anything about you. In a No Map world
this shows viewers something the game hides from you; `ShareInvasions = false`
turns it off.

**Streaming, or sharing the code widely?** `StreamerMode = true` makes the
session one-way: viewers see you exactly as before, and nothing they do reaches
your game — no pings, no pins on your minimap. It overrides `AcceptMapPings` and
`AcceptMapMarkers` without changing them, so turning it back off restores the
settings you had, and the relay indicator reads `one-way` while it is on. It does
not change what you send, because being watched is the point.

The relay keeps nothing on disk. The only thing the mod stores is the code and
reclaim token for worlds where it created the session, in
`BepInEx/config/ValheimRelay.session.json`. Delete that file and you get a fresh
code next time.

Traffic to the default relay is encrypted (`wss://`). If you point `RelayUrl` at
a `ws://` address, your position travels in the clear — fine for a relay on your
own machine, not fine over the internet.

## Configuration

Everything is defaulted; a fresh install needs no edits.

| Setting | Default | What it does |
|---|---|---|
| `Enabled` | `true` | Master switch |
| `RelayUrl` | `wss://valheimrelay.bobmitch.com/ws` | Relay address. Leave it alone unless you run your own |
| `MapUrl` | `https://bobmitch.com/valheim` | The map the copy button links to. Clear it to copy the bare code |
| `AnnounceInChat` | `true` | Print the code in chat when a session starts (local only) |
| `KeepAchievements` | `true` | Being modded no longer switches Steam achievements off. Cheats still do |
| `ShareMyPosition` | `true` | Broadcast your position |
| `ShareHealth` | `true` | Include health |
| `StreamerMode` | `false` | One-way: viewers see you, nothing they do reaches your game |
| `AcceptMapMarkers` | `true` | Let the map place pins on your minimap |
| `AcceptMapPings` | `true` | Let the map ping your game |
| `ShareMyPings` | `true` | Send the pings you make in game to the map |
| `ShareMyFog` | `false` | Show the map what you have explored. Needs `ShareMyPosition` |
| `ShareInvasions` | `true` | Show active jotun invasions on the map |
| `PositionInterval` | `1.0` | Seconds between updates, minimum 0.5 |
| `FogInterval` | `20` | Seconds between fog-of-war updates, 5 to 300 |
| `ToggleKey` | `F8` | Shows the panel, held with Shift |
| `ToggleRequiresShift` | `true` | Require Shift with `ToggleKey`. Off means a bare keypress |
| `PingStyle` | `Auto` | How a ping from the map is shown. Drop to `Map` or `Pin` if a game update breaks it |

## Troubleshooting

**The code changed and my browser stopped working.** The player who created the
session left, and the session was rebuilt under a new code. The mod tells you in
chat when this happens; paste the new code into the map.

**The panel says "looking for a session".** For the first few seconds after you
load in, the mod checks whether another player already has a session. If nobody
does, it starts one itself within about 15 seconds. If it stays on this for
longer, update the mod: before 0.1.3 it could wait for ever on a dedicated server.

**"This session is full."** Sixteen players is the limit. The panel has a retry
button for when someone leaves.

**Fog of war does not show on the map.** Check `ShareMyFog` and `ShareMyPosition`
are both on. If they are, look in `BepInEx/LogOutput.log` for a line saying fog
of war cannot be shared on this game build: a game update has moved something
the mod reads, and everything else keeps working.

**Nothing happens after a game update.** Check `BepInEx/LogOutput.log` for a line
from ValheimRelay. The mod is built to stay dormant and say so rather than break
your game, so a game update disables it rather than crashing you.
