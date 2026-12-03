# سرویس Top (راهنمای فارسی)

سرویس **Leaderboard، Ranking و Matchmaking** برای بازی‌های CloudFort. همهٔ
منابع زیر یک namespace بازی (`/v1/games/{game}`) قرار دارند، پس یک deployment
به همهٔ بازی‌ها سرویس می‌دهد و هیچ بازی نیازی به build جداگانه ندارد.

نسخهٔ انگلیسی کامل در `README.md` همین پوشه است؛ این سند ترجمهٔ همان مستندات
با حفظ اصطلاحات فنی است.

## مرجع API

مستند OpenAPI 3 داخل خود باینری کامپایل شده و با یک Swagger UI تعاملی سرو
می‌شود:

```
GET /docs           # مرور و اجرای API از مرورگر
GET /openapi.json   # نسخهٔ machine-readable اسپک
```

هر دو مثل `/health` بدون key باز هستند؛ قبل از داشتن کلید بخوانیدشان، بعد در
UI با **Authorize** یک کلید بفرستید. تمام endpointهایی که پایین‌تر آمده در همان
مستند با نمونهٔ request/response واقعی مستند شده‌اند.

## امکانات

- **Leaderboardها**: چند board مستقل برای هر بازی، در runtime تعریف و خوانده می‌شوند
- **انواع مقدار (value kind)**: `elo`، `high_score`، `sum`، `latest`، `time_best` (مقدار کمتر برنده است)
- **boardهای دوره‌ای**: یک board روزانه یا فصلی فقط یک id دیگر با `ttl_seconds` است، پس دوره‌های قدیمی خودشان منقضی می‌شوند
- **رنکینگ ELO**: با گزارش نتایج matchها بازمحاسبه می‌شود
- **Tierها**: Bronze ← Silver ← Gold ← Platinum ← Diamond ← Master ← Grandmaster
- **آمار بازیکن**: برد، باخت، streak، rank، percentile
- **Matchmaking**: صف FIFO با پنجرهٔ ELO که حین انتظار بزرگ‌تر می‌شود
- **تحلیل و آمار**: تاریخچهٔ matchها و آمار صف،اختیاری به InfluxDB
- **پشتیبان Redis**: sorted set برای هم رنکینگ و هم صف‌ها
- **دو نوع credential**: کلید بازی برای سرورِ بازی، و توکن امضاشدهٔ per-player که کلاینت می‌تواند همراه داشته باشد بدون اینکه ability ریست کردن board یا جعل نتیجه را پیدا کند

## API

همهٔ routeها با پیشوند `/v1/games/{game}` هستند. کلیدی که به یک game قید شده
فقط می‌تواند از namespace همان game استفاده کند. موارد زیر علاوه بر کلید،
توکن بازیکن را هم برای حساب خودشان قبول می‌کنند — به‌جز ساخت و ریست board و
صف و گزارش match؛ جدول کامل در بخش [توکن‌های بازیکن](#توکن‌های-بازیکن-player-tokens).

### Leaderboardها

```bash
# ساخت یا بروزرسانی یک board. kind پیش‌فرض "elo" است، direction از kind
# گرفته می‌شود، و ttl_seconds یک board دوره‌ای می‌سازد که خودش منقضی می‌شود.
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
POST /v1/games/{game}/leaderboards/{id}/reset   # پاک‌کردن مقدارها، نگه‌داشتن board
```

### Scoreها و Rankingها

```bash
POST /v1/games/{game}/leaderboards/{id}/scores
{ "player_id": "p1", "username": "Ali", "value": 980, "streak": 3 }

GET /v1/games/{game}/leaderboards/{id}/rankings?offset=0&limit=50
GET /v1/games/{game}/leaderboards/{id}/players/{playerID}

PUT /v1/games/{game}/leaderboards/{id}/players/{playerID}/username
{ "username": "ProGamer" }
```

روی board با kind=`elo` درخواست `/scores` رد می‌شود: rating فقط از مسیر
matchهای گزارش‌شده تغییر می‌کند، پس کلاینت نمی‌تواند rating خودش را بنویسد.

### نتایج Match

```bash
POST /v1/games/{game}/leaderboards/{id}/matches
{ "players": ["p1", "p2"], "winner": "p1", "duration": 240 }

GET /v1/games/{game}/leaderboards/{id}/matches?player_id=p1&limit=20
```

response rating جدید هر بازیکن را به همان ترتیب اعلام‌شده برمی‌گرداند، به‌صورت
لیست نه map — تا parserهای JSON سادهٔ موتورهای بازی (مثل JsonUtility در Unity)
بتوانند بخوانندش.

### صف‌ها (Queues)

صف‌ها را بازی در runtime تعریف می‌کند؛ سرویس به‌صورت پیش‌فرض هیچ صفی ندارد.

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

`leaderboard_id` مشخص می‌کند rating بازیکن از کجا خوانده می‌شود و نتیجهٔ
match در کدام board ثبت شود. پیش‌فرضش خودِ queue id است و آن board باید قبل
از ورود اولین بازیکن وجود داشته باشد.

### Matchmaking

```bash
POST /v1/games/{game}/queues/{queueID}/join
{ "player_id": "p1", "username": "Ali", "max_wait_ms": 15000, "rating_range": 200 }

# هر ثانیه بپرسید تا status برابر "matched" شود، بعد match.code را به‌عنوان room id صدا استفاده کنید
GET /v1/games/{game}/match-status?player_id=p1
GET /v1/games/{game}/matches/{code}
```

## اجرای محلی

```bash
go mod download
cp .env.example .env
# در .env مقدار AUTH_MODE و API_KEYS را ست کنید (یک کلید Callum مستقیم کار می‌کند)
go run .
```

## احراز هویت

هر کلید فقط به یک بازی دسترسی می‌دهد. تنظیم در `.env`:

```env
AUTH_MODE=static
API_KEYS=<key-1>:piole,<key-2>
```

ارسال credential در request:
- Query param: `?api_key=<key>` یا `?key=<key>`
- Header: `Authorization: Bearer <key>`
- Header: `X-API-Key: <key>`

```bash
curl -H "X-API-Key: $KEY" "http://localhost:8090/v1/games/piole/leaderboards"
```

با `AUTH_MODE=callum` کلید به‌جای env از جدول `accounts` دیتابیس MySQL سرویس
Callum اعتبارسنجی می‌شود و نام همان account تبدیل به namespace بازی می‌شود.
مسیرهای `/health`، `/docs` و `/openapi.json` بدون کلید سرو می‌شوند.

### قواعد شناسه‌ها (Identifiers)

identifierها در همهٔ مرزها اعتبارسنجی می‌شوند (ساخت token، نوشتن series در
InfluxDB و ...):

- `player_id`: `^[A-Za-z0-9][A-Za-z0-9_.-]{0,127}$` — حداکثر ۱۲۸ کاراکتر و
  بدون نقطه، چون فرمت توکن فیلدهایش را با `.` جدا می‌کند.
- `game`: `^[a-z0-9][A-Za-z0-9_-]{0,31}$`.

سقف طول عمداً سخاوتمندانه است: بازی‌ها شناسه‌هایی را پاس می‌دهند که خودشان
ساختارشان را تعیین نمی‌کنند؛ مثلاً uid وابسته به کافه‌بازار ۸۳ کاراکتر است.

### توکن‌های بازیکن (Player Tokens)

کلیدِ بازی یعنی کنترل کل بازی، پس هیچ‌وقت نباید داخل build منتشرشده برود.
برای callهایی که خود کلاینت می‌زند، سرورِ بازی یک توکن کوتاه‌مدت برای همان
حساب امضا (mint) می‌کند:

```bash
curl -X POST -H "X-API-Key: $KEY" -d '{"player_id":"uid-alice","scope":"write","ttl_seconds":43200}' \
     "http://localhost:8090/v1/games/piole/tokens"
```

کلاینت پاسخ را دقیقاً مثل کلید می‌فرستد. فرمت:

```
tp1.<game>.<player_id>.<scope>.<expires_unix>.<hmac-sha256 signature>
```

secret امضا را یک‌بار در دو طرف ست کنید و هیچ‌جای دیگر:

```env
TOP_TOKEN_SECRET=<openssl rand -hex 32>
```

اعتبارسنجی فقط یک HMAC با همان secret است؛ بدون MySQL، بدون Redis، بدون هیچ
خواندنی از storage در هر request — و دلیلش همین است که کلاینت می‌تواند هر
ثانیه `match-status` را poll کند. اگر secret خالی باشد، توکن بازیکن خاموش
می‌شود و کلیدها مثل قبل کار می‌کنند؛ پس بازی که توکن را محلی امضا می‌کند لازم
نیست endpoint بالا را public کند.

کارهایی که توکن می‌تواند و نمی‌تواند بکند:

| | کلید بازی | توکن بازیکن |
| --- | --- | --- |
| خواندن ranking، صف‌ها و جایگاه خودش | بله | بله |
| ثبت score، تغییر نام، ورود/خروج از صف | بله | فقط برای `player_id` خودش، با scope `write` |
| ساخت/بروزرسانی board، ثبت queue | بله | خیر |
| ریست board، گزارش نتیجهٔ match | بله | خیر |
| خواندن `match-status` یا match code بازیکن دیگر | بله | خیر |

توکن با scope `read` از هر نوع نوشتن محروم است، و توکنی که بخش game‌اش با
`{game}` مسیر یکی نباشد، همان بررسی چندمستأجریِ کلید را رد می‌کند.

## استقرار (Deploy)

```bash
GOOS=linux GOARCH=amd64 go build -o dist/top .
```

TLS داخل فرایند نیست؛ HTTPS روی reverse proxy (مثلاً nginx) بسته می‌شود.

## معماری

```
top/
├── main.go                   # سرور HTTP + workerها
├── internal/
│   ├── api/
│   │   ├── handler.go        # REST API لیدربرد
│   │   ├── match_handler.go  # endpointهای matchmaking
│   │   ├── stats_handler.go  # endpointهای آنالیتیکس
│   │   ├── docs.go           # سند OpenAPI جاسازی‌شده + Swagger UI
│   │   ├── openapi.json      # خودِ مرجع
│   │   ├── assets/           # docs.html + باندل vendored Swagger UI 5
│   │   ├── auth.go           # نگاشت کلید به namespace بازی
│   │   ├── playertoken.go    # ساخت و اعتبارسنجی توکن امضاشدهٔ بازیکن
│   │   ├── callum_auth.go    # احراز هویت از MySQL سرویس Callum
│   │   └── scope.go          # اعتبارسنجی شناسه‌ها + گارد tenant و scope
│   ├── matcher/
│   │   ├── matcher.go        # worker جفت‌کردن (tick ۵۰۰ms)
│   │   └── cleanup.go        # worker انقضا و آمار صف (هر ۱۰s)
│   ├── queue/queue.go        # عملیات صف روی Redis
│   ├── stats/influx.go       # آنالیتیکس InfluxDB (Flux)
│   ├── store/redis.go        # عملیات لیدربرد روی Redis
│   ├── models/               # ساختارهای داده (Leaderboard/Match)
│   └── ranking/elo.go        # محاسبهٔ ELO و tierها
└── go.mod
```

## لایهٔ داده

| Store    | کاربرد                                          |
|----------|--------------------------------------------------|
| Redis    | لیدربردها، صف‌ها، وضعیت match، تاریخچهٔ matchها |
| InfluxDB | روند rating، زمان‌بندی و میانگین انتظار صف      |
| MySQL    | احراز هویت (مشترک با Callum) — فقط در AUTH_MODE=callum |

## فرآیند Matchmaking

بازیکن وارد صف می‌شود و matcher (هر ۵۰۰ میلی‌ثانیه) تلاش می‌کند match بسازد:

1. **FIFO**: بازیکن‌ها به ترتیب زمان ورود مرتب‌اند
2. **پنجرهٔ ELO**: از `default_rating_range` صف شروع می‌شود
3. **گسترش**: پنجره هر ۵ ثانیه ۱۰٪ بزرگ‌تر می‌شود تا سقف `max_rating_range`
4. **ساخت match**: بازیکن‌ها صف را ترک می‌کنند و یک match code می‌گیرند
5. **Poll**: کلاینت `match-status` را می‌پرسد تا جواب `matched` بیاید

یک entry صف ۵ دقیقه و یک match code ۶۰ ثانیه عمر دارد، پس جستجوی رهاشده
خودش پاک می‌شود.

## مدل اعتماد (Trust Model)

سرویس فقط بازیکن‌ها را جفت می‌کند و یک code می‌دهد؛ بازی را اجرا نمی‌کند.

1. Top یک match می‌سازد و بازی `match.code` را به‌عنوان room id صدا به کار می‌برد
2. سرورِ بازی مالک match و نتیجهٔ رسمی آن است
3. فقط سرورِ بازی نتیجه را در `POST .../matches` گزارش می‌کند و ratingها آن‌جا جابه‌جا می‌شوند
4. کلاینت‌ها ranking می‌خوانند و score دوره ثبت می‌کنند، هرگز rating نه
5. کلاینت با توکن بازیکن call می‌زند؛ پس در worst case بیرون‌کشیدن credential
   از یک build فقط یک حساب و یک تایمر را در اختیار مهاجم می‌گذارد، نه کل بازی

## SDKهای کلاینت

- **Unity**: پکیج `Cloudfort.Top` در `Assets/Top` پروژه‌های بازی؛ مستقل و قابل
  export به `.unitypackage`. آدرس پایه و نام بازی در
  `Assets/Resources/top_config.json` است و توکن per-player از مسیر login خودِ
  بازی می‌آید.
- **PHP/Laravel**: در login توکن بازیکن را امضا می‌کند، مالک ساخت board و queue
  است و تنها فراخوان‌کننده‌ای است که نتیجهٔ match را گزارش می‌کند.

## تست

```bash
go test ./...
```

پوشش تستی شامل `internal/api/auth_test.go` (ماتریس دسترسی کلید/توکن، از جمله
تست رگرسیون شناسهٔ پلتفرمی بلند)، `internal/matcher/matcher_test.go` و
`internal/ranking/elo_test.go`.
