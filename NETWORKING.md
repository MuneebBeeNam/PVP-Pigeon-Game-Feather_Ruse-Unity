# Networking decisions

> The figures below were measured on the old market game. Since then movement has gained height, and each joined player
> flies their own bird and reports to the host. First reading while flying: 1.1 KB/s down and 0.6 KB/s up (direct, two
> players). This page will be measured again once shooting is in.


**Stack:** Netcode for GameObjects 3.3.1 on Unity Transport 6.7.0, started by Multiplayer Services 2.6.0
(versions from `Packages/manifest.json` and `packages-lock.json`, Unity 6000.7.1f1).
**Topology:** one player hosts through a relay. Up to 8 players, 30 ticks a second.

**Why:** a casual game with simple movement on phones. Prediction would cost CPU on every phone, so the player's own bird
reacts after one round trip. If instant response or fair hits at high ping become requirements, revisit this choice:
NGO has no rollback or lag compensation.

## Who owns what

| State | Writer | Readers |
|---|---|---|
| Bird movement and pecks (`FlockSync`) | Server | Everyone |
| Bird scarf, launcher, exposed, snowed | Server | Everyone |
| Which bird is yours, what you carry | Server | You only |
| Match state, end time, scores, map | Server | Everyone |
| Steering (unreliable, up to 8 a second), peck, throw | Client request | Server validates |
| Snowball flight and splat | Server events | Each machine draws its own |

Every bird is server-owned, whether a player drives it or not. **Never replicate `Brain`, `Agent` or an owner on a
bird: that would tell modified clients who the players are.** The host's own device does hold this information, so a
host can cheat. Ranked play would need a dedicated server.

Maps hold no network objects. NGO scene management is off, and each client loads the map named by `MatchManager.MapIndex`.

## Movement and data use

`FlockSync` on the match object replaces a `NetworkTransform` on each bird. Six times a second it sends one unreliable,
bit-packed packet holding only the birds that differ from what clients already predict. Each change is sent twice and one
bird per packet is refreshed in rotation, so lost packets repair themselves. Clients keep birds walking in between and
smooth out corrections. Players and flock birds go through the same test, so the packets don't show who is a player.

Measured 2026-12-26 with a counting UDP proxy between two processes, 30 birds, 20 s each, one joined player,
both directions together:

| | Before | After |
|---|---|---|
| Standing still, with IP/UDP headers | 13.6 KB/s | 1.1 KB/s |
| Steering and turning constantly, with IP/UDP headers | 15.3 KB/s | 1.6 KB/s |
| Same two, estimated through the encrypted relay (+75 bytes a packet) | 19.2 / 21.6 KB/s | 1.9 / 2.7 KB/s |
| Average distance between a drawn bird and its true position, local | 0.24 m | 0.05 m |

After, with 60 ms delay, 20 ms jitter and 3% loss: 0.13 m. Over the real relay at about 250 ms round trip: 0.18 m.

The host pays no relay traffic to itself, so per player this is 7/8 of the figure in a full match and 1/2 with two
players. Unity's free relay allowance works out at about 1.2 KB/s per player. What is left is mostly fixed cost per
packet, so the next saving would be fewer packets, at the cost of slower-feeling controls.

## Checked on 2026-12-26, two processes, relay, private match joined by code

- Both listed 30 birds, two different player birds, both server-owned.
- With 60 ms delay, 20 ms jitter and 3% loss added on the client: position, theft, launcher and scores matched.
- Leaving and rejoining mid-match: all 30 birds, scores and movement correct.
- Joined players' aim hits birds (it used to pass through them, because their colliders were off).
- Host left mid-match: both returned to the title, and the client was told why.

Not checked yet: more than 2 players, real phones, mobile data, Quick match between two players, and the data figures
reported by Unity's own dashboard.
