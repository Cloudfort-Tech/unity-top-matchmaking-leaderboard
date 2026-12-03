# Top Service

Leaderboard, Ranking & Matchmaking service for CloudFort games. Every resource
lives under a game namespace, so one deployment serves many games and no game
needs its own build.

> **فارسی:** راهنمای فارسی در `README.fa.md` همین پوشه است.

## Reference

The OpenAPI 3 document is compiled into the binary and served with an
interactive Swagger UI:

```
GET /docs           # browse and call the API from the browser
GET /openapi.json   # the machine-readable spec
```

Both are open, like `/health`: read them before you have a key, then use
**Authorize** in the UI to send one. Every endpoint listed below is documented
there with request and response examples taken from real calls.

## Features

- **Leaderboards**: many boards per game, declared and read at runtime
- **Value kinds**: `elo`, `high_score`, `sum`, `latest`, `time_best` (lowest wins)
- **Periodic boards**: a daily or seasonal board is another id with a `ttl_seconds` expiry, so old periods expire on their own
- **ELO Rating**: recalculated from reported match results
- **Tiers**: Bronze → Silver → Gold → Platinum → Diamond → Master → Grandmaster
- **Player Stats**: wins, losses, streaks, rank, percentile
- **Matchmaking**: FIFO queues with an ELO window that expands while waiting
- **Analytics**: match history and queue stats, optionally into InfluxDB
- **Redis-backed**: sorted sets for both rankings and queues
- **Two credentials**: a game key for the server, and a signed per-player token clients can hold without being able to reset a board or invent a result

## API

Every route is prefixed with `/v1/games/{game}`. A key bound to one game may
only use that game's namespace. Everything below the key also accepts a player
token for its own account, except board and queue creation, reset and match
reports — see [Player tokens](#player-tokens).

### Leaderboards

```bash
# Create or update a board. kind defaults to "elo", direction is derived
# from kind, ttl_seconds makes a period board expire by itself.
POST /v1/games/{game}/leaderboards
{
  "id": "score-weekly",
  "name": "Weekly score",
  "kind": "high_score",
  "direction": "higher",
  "ttl_seconds": 1209600
}

GET  /v1/games/{game}/leaderboards
GET  /v1/games/{game}/leaderboards/{id}
POST /v1/games/{game}/leaderboards/{id}/reset   # clear values, keep the board
```

### Scores and rankings

```bash
POST /v1/games/{game}/leaderboards/{id}/scores
{ "player_id": "p1", "username": "Ali", "value": 980, "streak": 3 }

GET /v1/games/{game}/leaderboards/{id}/rankings?offset=0&limit=50
GET /v1/games/{game}/leaderboards/{id}/players/{playerID}

PUT /v1/games/{game}/leaderboards/{id}/players/{playerID}/username
{ "username": "ProGamer" }
```

`/scores` is rejected on an `elo` board: a rating changes only through reported
matches, so a client cannot write its own rating.

### Match results

```bash
POST /v1/games/{game}/leaderboards/{id}/matches
{ "players": ["p1", "p2"], "winner": "p1", "duration": 240 }

GET /v1/games/{game}/leaderboards/{id}/matches?player_id=p1&limit=20
```

The response carries the new rating for each player, in the order they were
reported, as a list rather than a map so engine JSON parsers can read it.

### Queues

Queues are declared by the game at runtime; the service ships with none.

```bash
POST /v1/games/{game}/queues
{
  "queue_id": "ranked-1v1",
  "leaderboard_id": "elo-ranked",
  "min_players": 2,
  "max_players": 2,
  "default_wait_ms": 15000,
  "default_rating_range": 200,
  "max_rating_range": 400
}

GET    /v1/games/{game}/queues
GET    /v1/games/{game}/queues/{queueID}
GET    /v1/games/{game}/queues/{queueID}/stats
DELETE /v1/games/{game}/queues/{queueID}/leave?player_id=p1
```

`leaderboard_id` decides where a player's rating is read from, and where the
result of the matched game is expected to be reported. It defaults to the queue
id, and that board has to exist before anyone can join.

### Matchmaking

```bash
POST /v1/games/{game}/queues/{queueID}/join
{ "player_id": "p1", "username": "Ali", "max_wait_ms": 15000, "rating_range": 200 }

# Poll every second until status is "matched", then use match.code as the room id
GET /v1/games/{game}/match-status?player_id=p1
GET /v1/games/{game}/matches/{code}
```

## Run

```bash
# Install dependencies
go mod download

# Copy .env
cp .env.example .env
# Edit .env and set AUTH_MODE plus API_KEYS (a Callum key works as-is)

# Run
go run .
```

## Authentication

One key grants one game. Configure in `.env`:

```env
AUTH_MODE=static
API_KEYS=vc_live_...:piole,other-key
```

Authenticate requests via:
- Query param: `?api_key=<key>` or `?key=<key>`
- Header: `Authorization: Bearer <key>`
- Header: `X-API-Key: <key>`

```bash
curl -H "X-API-Key: $KEY" "http://localhost:8090/v1/games/piole/leaderboards"
```

`AUTH_MODE=callum` resolves the key against the Callum MySQL `accounts` table
instead, and the account name becomes the game namespace. `/health`, `/docs`
and `/openapi.json` are served without a key.

### Identifiers

Game and player identifiers are validated at every boundary, including minting
a token and the InfluxDB series written for stats:

- `player_id`: `^[A-Za-z0-9][A-Za-z0-9_.-]{0,127}$` — up to 128 characters, and
  never a dot, because the token format separates its fields with dots.
- `game`: `^[a-z0-9][a-z0-9_-]{0,31}$`.

The length cap is generous on purpose: games pass through platform identifiers
they do not shape, and a Cafebazaar-bound uid, for example, is 83 characters.

### Player tokens

A key is the whole game, so it never belongs in a shipped client. For calls the
client makes itself, the game server mints a short-lived token for one account:

```bash
curl -X POST -H "X-API-Key: $KEY" -d '{"player_id":"uid-alice","scope":"write","ttl_seconds":43200}' \
     "http://localhost:8090/v1/games/piole/tokens"
```

The client sends the answer exactly like a key. Format:

```
tp1.<game>.<player_id>.<scope>.<expires_unix>.<hmac-sha256 signature>
```

Set the signing secret once on both sides, and nowhere else:

```env
TOP_TOKEN_SECRET=generate-one-with-openssl-rand-hex-32
```

Verification is one HMAC against that secret: no MySQL, no Redis, no per-request
storage read, which is the whole reason a client may poll `match-status` every
second. An empty secret leaves player tokens off and keys working, so a game
that mints locally need not publish the endpoint above.

What a token can and cannot do:

| | game key | player token |
| --- | --- | --- |
| read rankings, queues and their own standing | yes | yes |
| submit a score, rename, join and leave a queue | yes | only for its own `player_id`, `write` scope |
| create or update a board, register a queue | yes | no |
| reset a board, report a match result | yes | no |
| read another player's `match-status` or match code | yes | no |

A `read` token is refused anything that writes, and a token whose game segment
is not the `{game}` in the path is refused by the same tenant check as a key.

## Deploy

```bash
GOOS=linux GOARCH=amd64 go build -o dist/top .
```

## Architecture

```
top/
├── main.go                   # HTTP server + workers
├── internal/
│   ├── api/
│   │   ├── handler.go        # Leaderboard REST API
│   │   ├── match_handler.go  # Matchmaking endpoints
│   │   ├── stats_handler.go  # Analytics endpoints
│   │   ├── docs.go           # Embedded OpenAPI document and Swagger UI
│   │   ├── openapi.json      # The reference itself
│   │   ├── assets/           # docs.html + the vendored Swagger UI 5 bundle
│   │   ├── auth.go           # Key to game namespace
│   │   ├── playertoken.go    # Minting and verifying signed player tokens
│   │   ├── callum_auth.go    # Callum MySQL auth
│   │   └── scope.go          # Identifier validation, tenant and scope guards
│   ├── matcher/
│   │   ├── matcher.go        # Pairing worker
│   │   └── cleanup.go        # Expiry and queue stats worker
│   ├── queue/queue.go        # Redis queue operations
│   ├── stats/influx.go       # InfluxDB analytics
│   ├── store/redis.go        # Redis leaderboard operations
│   ├── models/               # Data structures
│   └── ranking/elo.go        # ELO calculation and tiers
└── go.mod
```

## Data Layer

| Store    | Purpose                                          |
|----------|--------------------------------------------------|
| Redis    | Leaderboards, queues, match state, match history   |
| InfluxDB | Rating trends, queue timing and wait averages      |
| MySQL    | Auth (shared with Callum)                          |

## Matchmaking

Players join a queue and the matcher (runs every 500 ms) tries to form matches:

1. **FIFO**: Players are ordered by join time
2. **ELO window**: starts at the queue's `default_rating_range`
3. **Expansion**: the window grows 10 % every 5 seconds up to `max_rating_range`
4. **Match created**: players leave the queue and get a match code
5. **Poll**: clients poll `match-status` until it reports `matched`

A queue entry lives 5 minutes and a match code 60 seconds, so an abandoned
search cleans itself up.

## Trust model

The service pairs players and hands back a code; it does not run the game.

1. Top creates a match and the game uses `match.code` as its room id
2. The game backend owns the authoritative match and its result
3. Only the backend reports that result to `POST .../matches`, which moves the ratings
4. Clients read rankings and submit period scores, never ratings
5. Clients call with a player token, so pulling a credential out of a shipped
   build buys one account and a running clock rather than the whole game

## Client SDKs

- **Unity**: `Assets/Top` — the `Cloudfort.Top` package, self-contained and
  exportable as a `.unitypackage`. `Assets/Resources/top_config.json` holds the
  base url and game; the per-player token arrives from the game's own login.
- **PHP/Laravel**: mints player tokens at login, owns board and queue creation
  and is the only caller that reports match results.
