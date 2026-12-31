using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Cloudfort.Platform;
using Cloudfort.Top;

internal static class Program
{
    private static int failures;
    private static string lastRequest = "";

    private static void Check(string what, bool ok, object got = null)
    {
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + what + (ok ? "" : "  got: " + got));
        if (!ok) failures++;
    }

    // Answers by player id: what the service would say, and what may sit in front of it.
    private static async Task Serve(HttpListener listener)
    {
        while (true)
        {
            var context = await listener.GetContextAsync();
            _ = Task.Run(async () =>
            {
                string body = await new StreamReader(context.Request.InputStream).ReadToEndAsync();
                string all = context.Request.RawUrl + " " + body;
                if (!all.Contains("slow")) lastRequest = all;

                int status = 200;
                string answer = "{\"status\":\"queued\"}";
                if (all.Contains("idle")) answer = "{\"status\":\"idle\"}";
                if (all.Contains("paired")) answer = "{\"status\":\"matched\",\"match\":{\"code\":\"M1\",\"players\":[\"paired\",\"b\"],\"party_ids\":[\"sq\",\"other-party-1\"],\"wait_ms\":12}}";
                if (all.Contains("portal")) answer = "<html>sign in</html>";
                if (all.Contains("refused")) { status = 403; answer = "{\"error\":\"this player token is read only\"}"; }
                if (all.Contains("slow")) await Task.Delay(400);
                if (all.Contains("hang")) await Task.Delay(3000);

                var bytes = Encoding.UTF8.GetBytes(answer);
                context.Response.StatusCode = status;
                try { await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length); context.Response.Close(); }
                catch (Exception) { /* the client gave up */ }
            });
        }
    }

    private static async Task<int> Main()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint) probe.LocalEndpoint).Port;
        probe.Stop();
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        _ = Serve(listener);

        // .NET never proxies loopback, so the proxy checks use another host name.
        var proxy = new TcpListener(IPAddress.Loopback, 0);
        proxy.Start();
        Environment.SetEnvironmentVariable("http_proxy", "http://127.0.0.1:" + ((IPEndPoint) proxy.LocalEndpoint).Port);
        var top = new TopClient($"http://127.0.0.1:{port}/", "tp1.token", "piole", 1);

        await top.JoinQueueAsync("duel", "p1", partyId: "sq", partySize: 2);
        Check("party fields are sent", lastRequest == "/v1/games/piole/queues/duel/join {\"player_id\":\"p1\",\"party_id\":\"sq\",\"party_size\":2}", lastRequest);
        await top.JoinQueueAsync("duel", "p1", username: "ali \"x\"");
        Check("fields without a value are left out", lastRequest.EndsWith("{\"player_id\":\"p1\",\"username\":\"ali \\\"x\\\"\"}"), lastRequest);
        await top.SubmitScoreAsync("daily", "p1", 0.1 + 0.2);
        Check("a value keeps every digit", lastRequest.Contains("0.30000000000000004"), lastRequest);

        var idle = await top.GetMatchStatusAsync("idle");
        Check("no match unless matched", idle != null && idle.match == null);
        var paired = await top.GetMatchStatusAsync("paired");
        Check("a match carries parties and wait", paired?.match?.code == "M1" && paired.match.party_ids[1] == "other-party-1" && paired.match.wait_ms == 12);

        TopCall refused = new TopCall(), slow = new TopCall();
        var slowTask = top.GetPlayerRankAsync("daily", "slow", slow);
        var refusedResult = await top.GetPlayerRankAsync("daily", "refused", refused);
        Check("a refusal explains itself", refusedResult == null && refused.StatusCode == 403 && refused.Error == "this player token is read only", refused.Error);
        Check("a parallel call keeps its own result", await slowTask != null && slow.Error == null && slow.StatusCode == 200 && refused.StatusCode == 403, slow.Error);

        var portal = new TopCall();
        Check("a sign-in page is not a success", !await top.SetUsernameAsync("daily", "portal", "x", portal) && portal.Error == "the answer is not a Top response", portal.Error);
        var hang = new TopCall();
        Check("a stalled request times out", await top.GetPlayerRankAsync("daily", "hang", hang) == null && hang.Error == "request timeout", hang.Error);
        var none = new TopCall();
        Check("no credential, no request", await new TopClient("http://127.0.0.1:1", null, "piole").ListQueuesAsync(none) == null && none.Error == "no credential", none.Error);

        var far = new TopClient("http://top.invalid", "tp1.token", "piole", 1);
        await far.ListQueuesAsync();
        Check("the system proxy is not used by default", !proxy.Pending());
        TopClient.UseSystemProxy = true;
        await far.ListQueuesAsync();
        Check("the system proxy is used on request", proxy.Pending());

        SecureStore.Set("a", "first");
        SecureStore.Set("b", "second");
        Check("stored values come back", SecureStore.TryGet("a", out var a) && a == "first" && SecureStore.TryGet("b", out var b) && b == "second");

        Console.WriteLine(failures == 0 ? "all passed" : failures + " failed");
        return failures == 0 ? 0 : 1;
    }
}
