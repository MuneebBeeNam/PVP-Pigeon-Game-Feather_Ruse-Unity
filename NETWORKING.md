# Networking decisions

**Stack:** Netcode for GameObjects 3.3.1 on Unity Transport 6.7.0, started by Multiplayer Services 2.6.0
(versions from `Packages/manifest.json` and `packages-lock.json`, Unity 6000.7.1f1).
**Topology:** one player hosts through a relay. Up to 8 players, 30 ticks a second.

**Why:** friends can play without a paid server, and phones only simulate what they see. Movement and shots react at once
on the shooter's own screen, and the host has the last word on hits. NGO has no rollback, so the host keeps a short
trail of each bird instead (below). Ranked play would need a dedicated server, because the host's own device holds
everything and could cheat.

## Who owns what

| State | Writer | Readers |
|---|---|---|
| Your own bird's flight | You, reported to the host (unreliable, up to 12 a second) | The host checks speed, then shares it |
| All bird movement (`FlockSync`) | Host | Everyone |
| Gun in hand (`Armed`), knocked out | Host, after a request | Everyone |
| Which bird is yours, your health, your limited ammunition | Host | You only |
| Damage, knockouts, scores, pickups, clock, map | Host | Everyone |
| Shot effects | Host, one packed number per shot, unreliable | Everyone |
| Rockets, blasts, knockouts | Host, reliable | Everyone |

**Never replicate `Brain`, `Agent` or an owner on a bird: that would tell modified clients who the players are.** A bird
with its gun away looks the same on the network as an ordinary pigeon: `Armed` is `None`, and player and flock birds go
through the same movement test. `ReportRpc` goes to the host only.

Maps hold no network objects. NGO scene management is off, and each client loads the map named by `MatchManager.MapIndex`.

## Shots

1. The shooter's machine traces the shot and shows it straight away.
2. It sends the gun, muzzle position, direction and the bird it saw hit (`PlayerAgent.FireRpc`).
3. The host accepts it if the gun and ammunition allow it (`Arsenal.Accept`), the muzzle is within 3 m of the bird it
   knows, the target passed within 0.95 m of the line during the last 0.6 s, and no wall is in the way.
4. Only then does the shooter get a hit marker.

So a fair hit counts at high ping. The cost is that a player can sometimes be hit just after reaching cover.

## Data use

Ten times a second, `FlockSync` sends one unreliable, bit-packed packet holding only birds that differ from what clients
already predict. One bird a packet is refreshed in rotation, so lost packets repair themselves.

Measured 2026-12-27 with a counting UDP proxy between two Editor processes, 20 birds, one joined player, 15-18 s each,
both directions together:

| Joined player | With IP/UDP headers | Estimated through the encrypted relay (+75 bytes a packet) |
|---|---|---|
| Hidden, standing still | 1.8 KB/s | 3.2 KB/s |
| Moving and shooting | 2.5 KB/s | 4.2 KB/s |

That is about 0.5 MB for a two-minute match. The host uploads the shared part once per joined player. It is more than
the old walking-only game (1.1-1.6 KB/s) because birds now fly and shots must feel quick. Most of the rest is fixed cost per packet.

## Checked on 2026-12-27, two Editor processes on one PC

- Direct: every hit seen on the joined player's screen was confirmed (34 of 34, later 12 of 12).
- About 200 ms round trip with jitter and 2% loss added: 12 of 12.
- Real relay, private match joined by code, about 270 ms round trip: 41 of 42. Scores, clock and knocked-out birds
  matched, and birds were drawn 0.16 m (median) and 1.0 m (worst) from where the host had them.
- Picking up a gun by flying to it, over the relay.
- Leaving and rejoining mid-match. When the host leaves, the other player returns to the title and is told why.
- A hidden joined player shows no gun, harness or `Armed` value on the host.

**Real phone (Redmi Note 11) hosting, PC joining over the relay, 250-365 ms round trip, different maps chosen:** 30 of 32
hits confirmed, scores matched, and the phone held 60 fps. This found a bug the tests above missed because both sides had the
same map open: objects are created in the active scene, so a joiner swapping maps destroyed the match it had just received.
The same phone then joined a match hosted by the PC, again from another map, and played a kill replay at 60 fps.
`GameBoot.LoadMap` now moves network objects out of a map before unloading it. Always test joining with different maps.

Not checked yet: more than 2 players, two phones, mobile data, Quick match between two strangers, and the data
figures on Unity's own dashboard.
