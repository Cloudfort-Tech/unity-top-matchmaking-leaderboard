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
- **Matchmaking**: صف FIFO با پنجرهٔ ELO که حین انتظار بزرگ‌تر می‌شود، پارتی‌هایی که به‌صورت یک واحد در صف می‌ایستند، و سقف زمانی انتظار را خودِ فراخوان تعیین می‌کند
- **تحلیل و آمار**: تاریخچهٔ matchها و میانگین زمان انتظار صف از خود Redis خوانده می‌شود؛ نوشتن در InfluxDB اختیاری است
- **پشتیبان Redis**: sorted set برای هم رنکینگ و هم صف‌ها
- **مقیاس افقی**: حلقهٔ matcher روی یک lease ردیفی Redis اجرا می‌شود، پس چند instance هم‌زمان یک صف را جفت نمی‌کنند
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

ثبت دوبارهٔ یک صف جایش را با تعریف جدید پر می‌کند. یک instance که قبلاً دربارهٔ
همان صف جواب داده، تعریفش را حداکثر هر ۳۰ ثانیه دوباره می‌خواند؛ پس یک تغییر
حداکثر تا همان ۳۰ ثانیه طول می‌کشد به بقیه برسد. اما صفی که برای اولین بار ساخته
شده همان لحظه از همه‌جا دیده می‌شود.

`GET .../queues/{queueID}/stats` از روی همان matchهایی جواب می‌دهد که صف در یک
ساعت گذشته بسته است، پس بدون هیچ تنظیم آنالیتیکسی هم کار می‌کند:

```json
{
  "game": "piole",
  "queue_id": "ranked-1v1",
  "current_depth": 7,
  "window": "1h0m0s",
  "avg_wait_ms": 4120.5,
  "max_wait_ms": 11300,
  "matches_last_hour": 63
}
```

### Matchmaking

```bash
POST /v1/games/{game}/queues/{queueID}/join
{
  "player_id": "p1",
  "username": "Ali",
  "max_wait_ms": 15000,
  "rating_range": 200,
  "party_id": "squ-42",
  "party_size": 2
}

# هر ثانیه بپرسید تا status برابر "matched" شود، بعد match.code را به‌عنوان room id صدا استفاده کنید
GET /v1/games/{game}/match-status?player_id=p1
GET /v1/games/{game}/matches/{code}
```

`party_id` بازیکن‌هایی را که باید با هم match شوند گروه می‌کند. صف منتظر عضو
نرسده می‌ماند و پارتی ناقص را جفت نمی‌کند؛ match ساخته‌شده هم‌راستا با `players`
فیلد `party_ids` را دارد — یک مقدار به ازای هر بازیکن — تا بازی‌ای تیم‌بندی
دارد می‌تواند اعضای یک پارتی را در یک تیم بنشاند نه روبه‌روی هم.
`party_size` تعداد عضوهایی است که بازی انتظارش را دارد، و همان چیزی است که
ناقص‌بودن پارتی را معنادار می‌کند: یک `party_id` بدون `party_size` یعنی جست‌وجوی
تکی. پارتی بزرگ‌تر
از `max_players` همان لحظهٔ ورود رد می‌شود.

`max_wait_ms` ددلاین خودِ بازیکن است: حداقل ۱ ثانیه، حداکثر ۳۰ دقیقه، و اگر
اعلام نشود `default_wait_ms` صف. بعد از آن بازیکن دیگر قابل جفت‌شدن نیست و در
اولین tick از صف بیرون افتاده می‌شود. `rating_range` نقطهٔ شروع پنجره است و سقفش
`max_rating_range` صف است.

status با مقدار `matched` تمام match را می‌آورد و کلاینت می‌تواند همان code را
هم بخواند:

```json
{
  "code": "M1a2b3c4d",
  "game": "piole",
  "queue_id": "ranked-1v1",
  "players": ["p1", "p2"],
  "party_ids": ["squ-42", "squ-42"],
  "avg_rating": 1180,
  "wait_ms": 4120,
  "created_at": "2026-12-04T03:41:07Z",
  "expires_at": "2026-12-04T03:42:07Z"
}
```

`wait_ms` مدت واقعی انتظار طولانی‌ترین بازیکن است — همان عددی که به آمار بالا هم
می‌رود. match code را فقط بازیکن‌های خودِ match و کلید بازی می‌توانند بخوانند،
پس حدس زدنِ یک code به کسی جز بازیکنان چیزی لو نمی‌دهد.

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

identifierها در همهٔ مرزها اعتبارسنجی می‌شوند — چه آن‌جا که به کلید Redis تبدیل
می‌شوند، چه آن‌جا که به tag و مقدار InfluxDB:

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

با `SIGINT` یا `SIGTERM` متوقفش کنید: requestهای در جریان تمام می‌شوند، workerها
خاموش می‌شوند و lease صف به instance دیگری برگردانده می‌شود؛ لازم نیست مهلت
انقضای آن بگذرد.

TLS داخل فرایند نیست؛ HTTPS روی reverse proxy (مثلاً nginx) بسته می‌شود.

برای کلاینت مرورگری، origin باید در لیست مجاز باشد — وگرنه یک build منتشرشده
می‌تواند با کلیدِ دزدیده‌شدهٔ یک بازی به API بازی دیگری زنگ بزند:

```env
ALLOWED_ORIGINS=https://piole.cloudfort.ir,https://tanki.cloudfort.ir
```

تا این متغیر ست نشده باشد هر origin پذیرفته می‌شود (همان چیزی که یک build محلی
می‌خواهد)؛ بعد از ست‌شدن فقط همان‌ها echo می‌شوند، `X-API-Key` به
`Access-Control-Allow-Headers` اضافه می‌شود و پاسخ‌ها `Vary: Origin` می‌گیرند تا
کش مشترک، پاسخ یک بازی را به بازی دیگری ندهد.

## معماری

```
top/
├── main.go                   # سرور HTTP + workerها
├── internal/
│   ├── api/
│   │   ├── handler.go        # REST API لیدربرد
│   │   ├── match_handler.go  # endpointهای matchmaking
│   │   ├── stats_handler.go  # آمار صف، خوانده‌شده از Redis
│   │   ├── docs.go           # سند OpenAPI جاسازی‌شده + Swagger UI
│   │   ├── openapi.json      # خودِ مرجع
│   │   ├── assets/           # docs.html + باندل vendored Swagger UI 5
│   │   ├── auth.go           # نگاشت کلید به namespace بازی
│   │   ├── playertoken.go    # ساخت و اعتبارسنجی توکن امضاشدهٔ بازیکن
│   │   ├── callum_auth.go    # احراز هویت از MySQL سرویس Callum
│   │   ├── scope.go          # اعتبارسنجی شناسه‌ها + گارد tenant و scope
│   │   ├── auth_test.go      # ماتریس دسترسی کلید/توکن
│   │   ├── handler_test.go   # routeهای لیدربرد به‌صورت end-to-end
│   │   └── match_handler_test.go # جریان join → match → stats
│   ├── matcher/
│   │   ├── matcher.go        # جفت‌کردن، شامل گروه‌بندی پارتی
│   │   ├── loop.go           # tick مشترک دو worker، پشت lease
│   │   ├── queue_stats.go    # writer دوره‌ای آمار صف (هر ۱۰s)
│   │   ├── matcher_test.go   # جفت‌کردن و گسترش پنجره
│   │   └── loop_test.go      # تحویل lease بین instanceها
│   ├── queue/
│   │   ├── queue.go          # صف‌ها، matchها و تاریخچهٔ انتظار روی Redis
│   │   ├── lease.go          # claim توزیع‌شدهٔ حلقهٔ matcher
│   │   ├── queue_test.go     # ددلاین، پاك‌سازی، clamping، آمار پنجره
│   │   └── lease_test.go     # claim، renew، تصاحب، release
│   ├── stats/influx.go       # نوشتن در InfluxDB (اختیاری)
│   ├── store/
│   │   ├── redis.go          # عملیات لیدربرد روی Redis
│   │   └── store_test.go     # نوع مقدارها، ratingها، فصل، انقضا
│   ├── models/               # ساختارهای داده (Leaderboard/Match)
│   └── ranking/elo.go        # محاسبهٔ ELO و tierها
└── go.mod
```

## لایهٔ داده

| Store    | کاربرد                                                    |
|----------|-----------------------------------------------------------|
| Redis    | لیدربردها، صف‌ها، وضعیت match، تاریخچهٔ match، تاریخچهٔ انتظار، leaseها |
| InfluxDB | mirror اختیاری آنالیتیکس: matchها، آمار صف، روند rating |
| MySQL    | احراز هویت (مشترک با Callum) — فقط در AUTH_MODE=callum    |

InfluxDB فقط نوشتنی و اختیاری است. همهٔ عددهایی که API گزارش می‌کند — از جمله
میانگین زمان انتظار صف — از Redis خوانده می‌شود، همان‌جا که خودِ وضعیت زندگی
می‌کند؛ پس یک deployment بدون آنالیتیکس هم به `/stats` صادقانه جواب می‌دهد.

## فرآیند Matchmaking

بازیکن وارد صف می‌شود و matcher (هر ۵۰۰ میلی‌ثانیه) تلاش می‌کند match بسازد:

1. **FIFO**: بازیکن‌ها به ترتیب زمان ورود مرتب‌اند، و یک پارتی روی جایگاه عضوی که اول وارد شده می‌ایستد
2. **پارتی**: بازیکن‌های هم‌`party_id` یک واحدند؛ پارتی ناقص به‌جای match شدن صبر می‌کند
3. **پنجرهٔ ELO**: یک پارتی با میانگین rating اعضایش جفت می‌شود و پنجره از `default_rating_range` شروع می‌شود
4. **گسترش**: پنجره هر ۵ ثانیه ۱۰٪ بزرگ‌تر می‌شود تا سقف `max_rating_range`، بر پایهٔ انتظار طولانی‌ترین عضو
5. **ددلاین**: بازیکنی که از `max_wait_ms` خودش رد شود دیگر قابل جفت‌شدن نیست و در tick بعد از صف حذف می‌شود
6. **ساخت match**: بازیکن‌ها صف را ترک می‌کنند، جفت‌شدن با زمان انتظارش ثبت می‌شود، و یک match code می‌گیرند
7. **Poll**: کلاینت `match-status` را می‌پرسد تا جواب `matched` بیاید

هیچ چیزی پشتش باز نمی‌ماند: یک entry صف یک دقیقه بعد از همان waitی که گرفته منقضی
می‌شود (حداقل دو دقیقه)، یک match code ۶۰ ثانیه عمر دارد، صفی که کسی واردش نشود یک
ساعت بعد از آخرین نوشتن پاک می‌شود، و تاریخچهٔ انتظار یک صف بی‌استفاده بعد از دو
ساعت می‌رود.

### چند instance هم‌زمان

همهٔ instanceها می‌توانند کل API را سرو کنند و همه هم matcher را روشن داشته باشند:
هر حلقه قبل از جفت‌کردن یک lease کوتاه Redis را claim می‌کند، هر tick آن را renew
می‌کند، و در shutdown تمیز به دیگری تحویلش می‌دهد. instanceای که lease را نگیرد
فقط tick را رد می‌کند، پس هیچ‌وقت یک صف دو بار جفت نمی‌شود؛ و اگر یک instance
بمیرد، دیگر lease را تمدید نمی‌کند و خودش منقضی می‌شود.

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

مجموعهٔ تست روی یک Redis درون‌فرایندی (miniredis) اجرا می‌شود، پس به سرور و به هیچ
تنظیمی نیاز ندارد. پوشش:

- `internal/store/store_test.go` — پنج نوع مقدار، اعمال match (تک‌نفره، تیمی،
  مساوی)، tier، صفحه‌بندی، تاریخچه، ریست فصل، TTL و جداسازی بازی‌ها
- `internal/queue/queue_test.go` — ثبت و کش queue، موقعیت FIFO، clamping،
  پاک‌شدن عضوهای ghost و منقضی‌شده، آمار پنجره
- `internal/queue/lease_test.go` — claim، hold توسط دیگری، renew، تصاحب بعد از
  انقضا، release فقط توسط صاحب lease
- `internal/matcher/matcher_test.go` — گسترش پنجره و گروه‌بندی پارتی
- `internal/matcher/loop_test.go` — تحویل lease بین دو instance
- `internal/api/auth_test.go` و `internal/api/handler_test.go` و
  `internal/api/match_handler_test.go` — مسیرها با credential و scope واقعی،
  از جمله رگرسیون شناسهٔ پلتفرمی بلند
- `internal/ranking/elo_test.go` — ریاضیات ELO و tierها
