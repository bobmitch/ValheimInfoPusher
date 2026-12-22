# Jotun invasions on the live map: plan

Show active jotun invasions on the web map in live-viewer mode, including for a
viewer who opens the map after the invasion started.

Status: **both sides built and tested outside the game** (wire contract in
`PLAN.md` §3.8). Every in-game check is still to do, and neither side is released. Section numbers (§) refer to `PLAN.md`.

## Summary

- The mod sends a small `events` frame holding the **complete current list** of
  invasions. It sends it when the list changes, and when a map asks for state.
- Late viewers need no new request. The map already sends `request_state` on
  every connect, and the mod already answers it with `hello` and its markers.
  `events` joins that reply.
- There is no timer and no heartbeat. A session with no invasions sends nothing.
- The relay needs no change. It already carries `fog`, another type it doesn't know.

## What the game does

Read from `assembly_valheim.dll` (26 Nov 2026) and that day's asset export.
Not yet observed in a running game.

| Fact | Source |
|---|---|
| The event is `jotun_invasion`, the only persistent event defined | `_GameMain.prefab` |
| At most 3 at once, radius 100–300 m | same |
| It lands in Meadows, Black Forest, Swamp, Mountain or Plains, 1–12 km from the centre | same (`biomes: 31`) |
| It has **no time limit** (`hasDuration: 0`) | same |
| Destroying the orb in a Mork Halla end room starts one | `morkhalla_endcap01`, `morkhalla_endcap02` |
| Destroying the orb at the invasion ends it | `FimbulvinterOrb.prefab` (`_stopEvent: 1`) |
| The position is random, so the seed cannot predict it | `GenerateEventLocation` |
| The server sends all clients the full list on every change, and a client asks for it on joining | `PersistentEventSystem` |
| Active events are saved with the world | `PersistentEventSystem.Save` / `Load` |

Consequences:

- Any one modded player knows about every invasion, wherever they are. The
  server does not need the mod.
- An invasion started days ago is still in the list when a session begins.
- Once an invasion is ended, another orb can start a new one, so entries come
  and go within a session.

## Wire format (new §3.8)

`events`, mod → maps:

```json
{ "type": "events", "v": 1, "list": [
  { "id": 4, "kind": "jotun_invasion", "x": 2310.5, "z": -1874.2, "r": 212.4 }
] }
```

- `list` is the whole truth from this mod and **replaces** its previous list.
  There are no add or remove operations, so a repeated frame is harmless and a
  missed one is corrected by the next.
- `id` is the game's `eventId`. All mods in a world report the same id for the
  same invasion.
- `kind` is the game's internal name. The map owns the display text, so players
  using different languages don't produce different labels.
- `x`, `z` and `r` are world metres.
- The list is capped at 32 entries, which stays well under the 8192-byte limit.
- The relay stamps `playerId`, as on every mod frame.

This is not a `marker` because a marker has no radius, and because the relay also
sends markers to other modded players. They would get a second pin on top of the
one the game already draws.

## When it is sent

The mod remembers the last list it successfully queued on this connection.

| Situation | Sent? |
|---|---|
| Session becomes active, invasions exist | Yes, after `hello` |
| Session becomes active, none exist | No |
| An invasion starts or ends | Yes, within about 1 s |
| The last invasion ends | Yes, an empty list |
| A map sends `request_state`, invasions exist | Yes |
| A map sends `request_state`, none now, but some were sent earlier on this connection | Yes, an empty list |
| Any other time, including the 60 s `hello` | No |

**Late viewer:** map connects → `welcome` → map sends `request_state` → each mod
replies with `hello`, `events`, then its markers. The existing 5 s cooldown merges
simultaneous requests, so the wait is normally well under a second and at worst
about 5 s.

**Cost:** about 130 bytes for one invasion and 290 for three. With 16 modded
players, a late join costs under 5 KB in total, once.

**Recovery:** if either side reconnects, the rules above resend the list. If the
outbound queue refuses a frame, the remembered list is not updated, so the next
check tries again.

## Mod work (this repository)

**Core**

1. `FrameTypes.cs`, `Frames.cs`, `FrameCodec.cs`: add the `events` type, a
   `WorldEvent` value (id, kind, x, z, r) and `WriteEvents`.
2. New `Session/EventSync.cs`: holds the current list and the last list sent, and
   decides whether a frame is due. Pure logic, tested without the game.
3. `RelaySession.cs`:
   - `SubmitEvents(list)`, called by the plugin.
   - Send from `TickActive` when `EventSync` says so.
   - Send from `ReplayState`, straight after `SendHello`.
   - Reset the sent state in `HandleWelcome` and `HandleClosed`, next to
     `_fog.OnConnectionChanged()`.
   - Make `EnqueueReliable` return whether the frame was accepted.

**Plugin**

4. `GameBridge.TryReadEvents`: read
   `PersistentEventSystem.instance.m_activePersistentEvents.list`.
   - Copy the values out. The game overwrites the list in place.
   - Fail soft like the fog reader: one log line if the type or a field is
     missing, and everything else keeps working.
5. `RelayBehaviour.Update`: read once a second and submit. This is a local read
   of at most three entries, not network traffic.
6. `Config.cs`: `ShareInvasions` under Privacy, default **on**, read live.
   Turning it off submits an empty list, which clears the map.

**Docs:** §3.8 in `PLAN.md`, both READMEs, and the changelog.

## Map work (`ValheimMap/GIT/valheim-map`)

1. `src/live/protocol.js`: add the frame type and `readEvents`. Drop entries
   without a finite `x`, `z` and `r > 0`, and cap the list at 32.
2. `src/live/session.js`:
   - Store the list on the **player record** that sent it, replacing the old one.
   - `player_left` then removes it with the player, and a map reconnect keeps it
     until the fresh reply arrives. Neither needs new code.
   - Add `invasions()`: the combined lists of all connected players, one entry
     per `id`, newest report winning.
3. `src/ui/live.js`:
   - Add `events` to the **live** branch of `frameToDraw` only. Recordings
     return none.
   - Draw a true-scale translucent circle, a fixed-size icon at its centre and a
     "Jotun invasion" label. The icon matters because a 200 m circle is only a
     few pixels wide when zoomed out.
   - Draw beneath trails, markers and players. The existing `mayDraw` check
     already hides everything when the world doesn't match.
   - Hover card: name, coordinates, radius. Pick on the icon only, after players
     and markers, so a large circle never blocks a click.
   - Add a panel line, "2 jotun invasions active", shown only when there are any.
   - Show an unknown `kind` as a generic "World event", so a future game event
     still appears.
4. Update `WS_RELAY_PLAN.md` and `mod-instructions.html`, then run
   `npm run build:sw`.

The live layer has its own canvas, so this never redraws the static map markers.

## Behaviour to accept

- Invasions disappear when the last connected modded player leaves, as players
  do. A brief relay drop therefore blinks them off until the mod reconnects.
- No Map worlds: the game hides invasion pins there, and this would reveal them.
  The live map already shows player positions in those worlds, so the default
  stays on and `ShareInvasions` is the opt-out.
- Older mod with newer map: no invasions shown. Newer mod with older map: the
  frame is ignored. Either can ship first.

## Tests

**Core**
- Nothing is sent when there have never been invasions.
- One frame per change, and none while the list is unchanged.
- The last invasion ending sends an empty list.
- `request_state` returns the list after `hello`, and two requests inside the
  cooldown produce one reply.
- A reconnect resends, and a refused enqueue retries.
- The largest list fits in one frame.

**Integration, against `tools/devrelay`**
- A map that joins **after** the event was sent receives it.
- Another mod in the room does not.

**Map**
- Malformed entries are dropped.
- A new list replaces the old one, and an empty list clears it.
- Two mods reporting the same `id` draw one invasion. One leaving keeps it, and
  both leaving removes it.
- Nothing is drawn in a recording or when the world doesn't match.

**In game**
1. Start an invasion, by orb or with `pevents start jotun_invasion`. Check that
   the web map matches the in-game circle.
2. Open a second browser afterwards, and reload the first. Both show it.
3. Restart the game with an invasion active. It appears without a new trigger.
4. Destroy the invasion's orb. It clears within a couple of seconds.
5. Repeat 1, 2 and 4 as a client on a vanilla dedicated server.

## Order of work

1. Confirm in game that a joined client's list is filled in. The mod logs
   `world events on the map: N` whenever the list changes. The whole design
   rests on this.
2. Write §3.8.
3. Mod Core and its tests, then the plugin.
4. Map reader and session, then drawing and panel. Can run in parallel with 3.
5. In-game checks, then release the map first and the mod second.

## Not included

- Showing which Mork Halla dungeons still have an intact orb. Clients only know
  about areas loaded near them, so this needs a different design.
- Showing invasions in recordings, or remembering them after everyone leaves.
