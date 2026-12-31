# Top SDK for Unity

Leaderboards, ratings and matchmaking for Unity games, on the
[Cloudfort Top](https://top.cloudfort.ir) service. It is one plain C# client with
no scene objects, no settings asset and no third-party packages.

> **فارسی:** [README.fa.md](README.fa.md)

Unity 2021.3 or newer. HTTP reference: <https://top.cloudfort.ir/docs>

## Install

**Package file.** Download [`Top-0.0.3.unitypackage`](Top-0.0.3.unitypackage) from this
repository and open it with *Assets > Import Package > Custom Package*. The files land in
`Assets/Top`, and an import over version 0.0.2 updates them in place.

**Package Manager.** Choose *Add package from git URL* and paste:

```
https://github.com/cloudfort-tech/unity-top-matchmaking-leaderboard.git
```

Use one of the two, not both. If your game code has its own assembly definition,
add `Cloudfort.Top` to its references.

## Connect

```csharp
using Cloudfort.Top;

var top = new TopClient("https://top.cloudfort.ir", playerToken, "my-game");
```

The credential is either of these:

| Credential | Where it belongs | What it can do |
|---|---|---|
| Player token (`tp1.…`) | the game client | read boards, report and search for its own player |
| Game key | your game server only | everything, including creating and resetting boards |

**Never ship a game key inside a build.** Your server mints a short-lived token
for each player at login. When it sends a new one, assign it to `top.Credential`.

## Leaderboards

```csharp
// On the game server, with the game key.
await top.SaveLeaderboardAsync("daily-2026-01-01", TopKind.HighScore, ttlSeconds: 86400);

// In the game.
TopStanding me = await top.SubmitScoreAsync("daily-2026-01-01", playerId, 1250);
TopRankings page = await top.GetRankingsAsync("daily-2026-01-01", limit: 20);
if (page != null)
{
    foreach (TopEntry row in page.entries)
    {
        Debug.Log($"{row.rank}. {row.username} {row.value}");
    }
}
```

Results on an Elo board come from the game server. The winner must be one of the
players:

```csharp
await top.SubmitMatchAsync("ranked", new[] { "ali", "sara" }, winner: "ali");
await top.SubmitMatchAsync("ranked", new[] { "ali", "sara" }, draw: true);
```

## Matchmaking

```csharp
var join = new TopCall();
if (await top.JoinQueueAsync("duel", playerId, call: join) == null)
{
    // Without a clear refusal (4xx) the join may have gone through, so take it back.
    bool refused = join.StatusCode >= 400 && join.StatusCode < 500;
    if (!refused) await top.LeaveQueueAsync("duel", playerId);
    return;
}

int idlePolls = 0;
while (true)
{
    TopMatchStatus status = await top.GetMatchStatusAsync(playerId);
    if (status?.status == "matched")
    {
        EnterRoom(status.match.code); // the same code for every player
        break;
    }
    // One idle answer can fall in the moment a match is being made, so end on two.
    idlePolls = status?.status == "idle" ? idlePolls + 1 : 0;
    if (idlePolls == 2) break; // the search ended without a match
    await Task.Delay(1500);
}
```

Call `LeaveQueueAsync` when the player cancels.

Friends who must land in the same match all send the same party:

```csharp
await top.JoinQueueAsync("squads", playerId, partyId: partyId, partySize: 3);
```

Whoever knows a party id can join that party, so make it random and share it with
the members only.

## Errors

A call that fails returns `null` (or `false`) and never throws for a network or
service problem. Pass a `TopCall` to learn why:

```csharp
var call = new TopCall();
var standing = await top.GetPlayerRankAsync("ranked", playerId, call);
if (standing == null) Debug.Log($"{call.StatusCode}: {call.Error}");
```

`StatusCode` is 0 when no answer arrived. `top.LastError` holds the same text for
the call that finished last, so use a `TopCall` when calls run in parallel. The
client also logs each failure as a warning; set `LogFailures = false` to stop that.

Call the client from Unity's main thread.

## Platforms and proxies

- Requests skip the system proxy, because the one a VPN client leaves behind often
  stalls them. If your players need a proxy to get online, set
  `TopClient.UseSystemProxy = true` before the first call.
- A WebGL build sends requests through the browser, so the browser's own proxy
  applies and the service has to list your site in `ALLOWED_ORIGINS`.

## SecureStore

`Cloudfort.Platform.SecureStore` keeps a short-lived token between launches,
encrypted and tied to the device. It stops casual reading and copying. It does not
stop someone who controls the device, so never keep a game key there.

## Development

```
cd Tests~/Compile && dotnet build                # against Unity's reference assemblies
cd Tests~/Compile && dotnet build -p:Web=true    # the WebGL code path
cd Tests~/Client && dotnet run                   # behaviour, against a local server
python3 Tools~/build-unitypackage.py             # writes Top-<version>.unitypackage
```

## Changes

### 0.0.3

- Requests no longer hang behind a dead system proxy.
- The WebGL code path no longer needs Unity 2023.1.
- Parallel calls each get their own error through `TopCall`.
- An answer that is not from Top, such as a Wi-Fi sign-in page, is now a failure.
- Party search: `partyId` and `partySize` on `JoinQueueAsync`.
- `status.match` is null until a match is found.
- New fields: `draws`, `party_ids`, `wait_ms`, `window` and `max_wait_ms`.
- `SecureStore` derives its keys once, so repeated reads are fast.
- The code now lives in an assembly named `Cloudfort.Top`.
