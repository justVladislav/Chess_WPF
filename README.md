# Chess

Two-player chess: on one computer or online through your own server.
The client is WPF (.NET 10), the server is ASP.NET Core SignalR. The server runs the game:
it validates moves, keeps the clocks and decides how the game ends.

## Projects

| Folder | Contents |
|---|---|
| `Chess.Core` | Rules: moves, check, checkmate, stalemate, castling, en passant, promotion, draws by rule |
| `Chess.Server` | Server: rooms, clocks, the `/chess` hub |
| `Chess.Wpf` | Client `ChessClient.exe` (WPF) |
| `Chess.Tests` | Tests: rules, server, view models without windows, end-to-end client–server |

## Requirements

- **Players:** Windows 10/11 x64. Nothing to install: the archive includes its own copy of .NET.
- **Building:** Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download).

## Quick start from the archives

There are two archives: `ChessServer-win-x64-<version>.zip` and `ChessClient-win-x64-<version>.zip`.
Download them from the [Releases](../../releases) page, or build them yourself with `publish.ps1`
(see below). The green **Code → Download ZIP** button gives the source code, not these archives.

Only the person running the server needs the server archive. Every player needs the client archive.

### Server

1. Unpack the server archive and run `Chess.Server.exe`. Keep the console window open.
2. The port is set in `appsettings.json` next to the exe, 7001 by default:
   ```json
   "Kestrel": { "Endpoints": { "Http": { "Url": "http://0.0.0.0:7001" } } }
   ```
3. To let other computers connect, open the port in the firewall
   (PowerShell as administrator):
   ```powershell
   netsh advfirewall firewall add rule name="Chess Server" dir=in action=allow protocol=TCP localport=7001
   ```

**As a Windows service** (no console window to keep open; PowerShell as administrator, use your own path):

```powershell
sc.exe create ChessServer binPath= "C:\Chess\Server\Chess.Server.exe" start= auto
sc.exe start ChessServer
# stop and remove:
sc.exe stop ChessServer
sc.exe delete ChessServer
```

**Linux:** `.\publish.ps1 -ServerRuntime linux-x64`, then run `./Chess.Server` on the server.

### Client

1. Unpack the client archive.
2. Set the server address in `appsettings.json` next to `ChessClient.exe`:
   ```json
   { "ServerUrl": "http://192.168.1.10:7001/chess" }
   ```
   Or pass it on the command line: `ChessClient.exe --server http://192.168.1.10:7001/chess`.
3. Run `ChessClient.exe`.

## How to play

**On one computer:** *Local* → choose the time control → the game starts.

**Online:**

1. Host: *Online* → *Create Room* → *Create Room*. A **Room ID** appears; send it to your opponent.
2. Guest: *Online* → *Join Room* → enter the Room ID → *Connect*.
3. The host chooses the time control and clicks *Start Online Game*. The host plays White.

During an online game the players can talk in the **Chat** panel on the right (Enter or *Send*).
The server does not store the chat: it is gone after the client restarts.

If the client closed in the middle of a game: *Online* → *Join Room* → the same Room ID →
*Rejoin White* or *Rejoin Black*. The position, move history and clocks come back from the server.
The client recovers from short connection drops on its own; if the server does not respond
for more than ~40 seconds, the *Rejoin* window appears.

A game ends by checkmate, stalemate, resignation, draw by agreement, on time, and by
draws by rule: threefold repetition, the 50-move rule and insufficient material.
Running out of time when the opponent has insufficient material is a draw.

## Build and test

```powershell
dotnet build Chess.slnx
dotnet test Chess.Tests
```

The tests start a real server in-process on a free port, so there is no need to run
the server separately.

### Building for distribution

```powershell
.\publish.ps1                       # version 1.0.0, Windows server
.\publish.ps1 -Version 1.0.1 -ServerRuntime linux-x64
```

The output goes to `artifacts\`: the client as a single `ChessClient.exe` (~67 MB) with `appsettings.json`,
and the server folder, both zipped.

## Client files

`%LOCALAPPDATA%\ChessWpf\`:

- `Logs\client.log` — client error log;
- `Sessions\` — tokens for Rejoin (encrypted with DPAPI; files older than one day are deleted at startup).

## CI

`.github/workflows/ci.yml`: every push and pull request builds and tests on `windows-latest`.
A `v*` tag (for example, `v1.0.0`) also builds the archives with `publish.ps1` and
publishes them as a GitHub Release.
