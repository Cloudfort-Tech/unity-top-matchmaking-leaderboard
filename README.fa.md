<div dir="rtl">

# SDK یونیتی Top

جدول امتیازات، رتبه‌بندی و حریف‌یابی برای بازی‌های یونیتی، روی سرویس
[Cloudfort Top](https://top.cloudfort.ir). فقط یک کلاینت ساده‌ی C# است و به آبجکت
صحنه، فایل تنظیمات یا پکیج جانبی نیاز ندارد.

حداقل نسخه‌ی یونیتی 2021.3 است. مرجع کامل API: <https://top.cloudfort.ir/docs>

## نصب

**با فایل پکیج:** فایل [`Top-0.0.3.unitypackage`](Top-0.0.3.unitypackage) را از همین
مخزن بگیرید و از مسیر *Assets > Import Package > Custom Package* باز کنید. فایل‌ها در
`Assets/Top` قرار می‌گیرند. اگر نسخه‌ی 0.0.2 را دارید، همان فایل‌ها به‌روز می‌شوند.

**با Package Manager:** گزینه‌ی *Add package from git URL* را بزنید و این آدرس را وارد کنید:

<div dir="ltr">

```
https://github.com/cloudfort-tech/unity-top-matchmaking-leaderboard.git
```

</div>

فقط یکی از این دو روش را استفاده کنید. اگر کد بازی شما assembly definition جدا دارد،
`Cloudfort.Top` را به References آن اضافه کنید.

## اتصال

<div dir="ltr">

```csharp
using Cloudfort.Top;

var top = new TopClient("https://top.cloudfort.ir", playerToken, "my-game");
```

</div>

| اعتبارنامه | جای درست | توانایی |
|---|---|---|
| توکن بازیکن (`tp1.…`) | داخل بازی | خواندن جدول‌ها و ثبت امتیاز و جست‌وجو برای همان بازیکن |
| کلید بازی | فقط سرور بازی | همه‌چیز، از جمله ساختن و ریست جدول |

**کلید بازی را هرگز داخل خروجی بازی نگذارید.** سرور شما هنگام ورود، برای هر بازیکن یک
توکن کوتاه‌عمر می‌سازد. هر بار توکن تازه رسید، آن را در `top.Credential` بگذارید.

## جدول امتیازات

<div dir="ltr">

```csharp
// On the game server, with the game key.
await top.SaveLeaderboardAsync("daily-2026-01-01", TopKind.HighScore, ttlSeconds: 86400);

// In the game.
TopStanding me = await top.SubmitScoreAsync("daily-2026-01-01", playerId, 1250);
TopRankings page = await top.GetRankingsAsync("daily-2026-01-01", limit: 20);
```

</div>

نتیجه‌ی مسابقه در جدول Elo را سرور بازی ثبت می‌کند و برنده باید یکی از بازیکن‌ها باشد:

<div dir="ltr">

```csharp
await top.SubmitMatchAsync("ranked", new[] { "ali", "sara" }, winner: "ali");
await top.SubmitMatchAsync("ranked", new[] { "ali", "sara" }, draw: true);
```

</div>

## حریف‌یابی

<div dir="ltr">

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

</div>

اگر بازیکن منصرف شد، `LeaveQueueAsync` را صدا بزنید.

دوستانی که باید در یک مسابقه باشند، همه یک گروه یکسان می‌فرستند:

<div dir="ltr">

```csharp
await top.JoinQueueAsync("squads", playerId, partyId: partyId, partySize: 3);
```

</div>

هرکس شناسه‌ی گروه را بداند می‌تواند وارد آن شود. پس آن را تصادفی بسازید و فقط به اعضا بدهید.

## خطاها

تماس ناموفق `null` یا `false` برمی‌گرداند و برای مشکل شبکه یا سرویس استثنا پرتاب نمی‌کند.
برای فهمیدن علت، یک `TopCall` بدهید:

<div dir="ltr">

```csharp
var call = new TopCall();
var standing = await top.GetPlayerRankAsync("ranked", playerId, call);
if (standing == null) Debug.Log($"{call.StatusCode}: {call.Error}");
```

</div>

اگر هیچ جوابی نرسیده باشد، `StatusCode` صفر است. `top.LastError` فقط خطای آخرین تماس
تمام‌شده را دارد، پس برای تماس‌های هم‌زمان از `TopCall` استفاده کنید. کلاینت را از ترد
اصلی یونیتی صدا بزنید.

## پلتفرم و پراکسی

- درخواست‌ها از پراکسی سیستم رد نمی‌شوند، چون پراکسی به‌جامانده از VPN معمولاً آن‌ها را
  معطل می‌کند. اگر بازیکنان شما برای اتصال به پراکسی نیاز دارند، پیش از اولین تماس
  `TopClient.UseSystemProxy = true` بگذارید.
- در خروجی WebGL مرورگر درخواست را می‌فرستد. پس پراکسی مرورگر اعمال می‌شود و سایت شما
  باید در `ALLOWED_ORIGINS` سرویس باشد.

## SecureStore

`Cloudfort.Platform.SecureStore` توکن کوتاه‌عمر را رمزشده و وابسته به همان دستگاه نگه
می‌دارد. جلوی خواندن و کپی ساده را می‌گیرد، ولی نه جلوی کسی را که کنترل دستگاه را دارد.
پس کلید بازی را هرگز آنجا نگذارید.

فهرست تغییرات و دستورهای توسعه در [README.md](README.md) است.

</div>
