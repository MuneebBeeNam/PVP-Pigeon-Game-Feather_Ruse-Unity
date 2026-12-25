# Networking decisions

**Stack:** Netcode for GameObjects 3.3.1 on Unity Transport 6.7.0, started by Multiplayer Services 2.6.0
(versions from `Packages/manifest.json` and `packages-lock.json`, Unity 6000.7.1f1).
**Topology:** one player hosts through a relay. Up to 8 players, 30 ticks a second.

**Why:** a casual game with simple movement on phones. Prediction would cost CPU on every phone, so the player's own bird
reacts after one round trip. If instant response or fair hits at high ping become requirements, revisit this choice:
NGO has no rollback or lag compensation.

## Who owns what

| State | Writer | Readers |
|---|---|---|
| Bird position, scarf, launcher, exposed, snowed | Server | Everyone |
| Which bird is yours, what you carry | Server | You only |
| Match state, end time, scores, map | Server | Everyone |
| Steering (unreliable, up to 20 a second), peck, throw | Client request | Server validates |
| Snowball flight and splat | Server events | Each machine draws its own |

Every bird is server-owned, whether a player drives it or not. **Never replicate `Brain`, `Agent` or an owner on a
bird: that would tell modified clients who the players are.** The host's own device does hold this information, so a
host can cheat. Ranked play would need a dedicated server.

Maps hold no network objects. NGO scene management is off, and each client loads the map named by `MatchManager.MapIndex`.

## Checked on 2026-12-26, two processes, relay, private match joined by code

- Both listed 30 birds, two different player birds, both server-owned.
- With 60 ms delay, 20 ms jitter and 3% loss added on the client: position, theft, launcher and scores matched.
- Host left mid-match: both returned to the title, and the client was told why.

Not checked yet: more than 2 players, real phones, mobile data, Quick match between two players, joining mid-match.
