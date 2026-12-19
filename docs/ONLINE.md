# Online versus

Two players, direct connection, rollback netcode. Status: the netcode is tested without Unity (see below); the
in-game menus and how it feels have not been run by anyone yet.

## Playing a match

1. Both players need the **same build**. In Unity: `Scrap Circuit > Build Windows Only`, then send the whole
   `Builds/Windows` folder (zip it). A different build is refused with a message, because the game data must match.
2. The two computers must be able to reach each other. Pick one:
   - **Virtual LAN app (easiest).** Both install Tailscale or ZeroTier and join the same network. Use the address
     that app shows for the host's computer (Tailscale addresses start with `100.`).
   - **Port forwarding.** The host forwards UDP port **7777** on their router to their computer and gives the
     joiner their public internet address. Windows may ask to allow the game through the firewall: say yes.
   - **Same network or same computer.** Use the host's local address, or `127.0.0.1` for two copies on one PC.
3. Host: `PLAY > ONLINE VERSUS > HOST A MATCH`. The screen lists this computer's addresses.
4. Joiner: `PLAY > ONLINE VERSUS > JOIN A MATCH`, type the host's address, press Enter. The last address is remembered.
5. The match starts when both sides are connected. The host is on the left. Both players use their player 1 controls.
6. After the match, both pick `REMATCH` to play again on the same connection.

Testing alone: run the built game and the Unity editor (or two built copies) on one PC, host in one, join
`127.0.0.1` in the other. Only the focused window reads the keyboard.

Nobody can pause an online match; Start opens a menu while the fight keeps running. The line at the bottom left
shows how many frames are being guessed and how many rollbacks happened.

## How it works

- `Assets/Scripts/Sim/Net/Rollback.cs`: `RollbackSession`. Each side runs its own `GameSim`; only inputs cross the
  network. Local input is delayed 2 frames. The other player's input is predicted (last input repeats) for up to 8
  frames; a wrong guess restores the snapshot of that frame and re-simulates. Packets carry every unacknowledged
  input, so loss needs no resend logic. A checksum every 32 confirmed frames detects desyncs. A side that runs ahead
  waits a frame now and then (time sync). Events that only appear after a correction (a hit that really happened)
  are presented late; events from a wrong guess are not taken back.
- `Assets/Scripts/Sim/Net/Lobby.cs`: `UdpLink` (non-blocking UDP, host locks onto the first valid hello) and
  `NetLobby` (protocol version and data fingerprint check; the host sends seed, rounds and input delay).
- `Assets/Scripts/Game/Online.cs`: menus and `OnlineFlow`. `MatchRunner` steps through `RollbackSession` when
  `MatchSetup.Online` is set.

## Tests

- `Tests/ScrapCircuit.Tests/RollbackTests.cs`: two sims play full CPU matches through `FakeNetwork` with delay,
  jitter, loss and duplication; each side must equal an offline replay of the confirmed inputs. Also silence,
  desync detection, time sync, the lobby, stale packets, and a full match over real loopback UDP sockets.
- Two processes: `dotnet run --project Tests/Headless -c Release -- --net-host 17777` and, in another terminal,
  `-- --net-join 127.0.0.1:17777`. Both must print the same `RESULT` line.

## Not built yet

Room codes, a relay server or Steam invites (so nobody needs a virtual LAN app or port forwarding), spectators,
a ping display, input delay setting, and smoothing of visual pops after a rollback.
