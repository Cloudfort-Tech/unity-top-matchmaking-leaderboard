using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.Net.Http;
using System.Threading;
#endif

namespace Cloudfort.Top
{
    /// <summary>
    /// Client for the Cloudfort Top service (leaderboards and matchmaking).
    ///
    /// Everything that identifies a deployment, a game or a player is supplied
    /// by the caller: nothing is read from a file, an inspector field or a
    /// scriptable object, so the same build can be reused by any game.
    ///
    /// The client speaks whichever credential it is given. A game key reaches
    /// every operation and must stay on the game server; a player token is
    /// short-lived, so <see cref="Credential"/> is settable and the caller is
    /// expected to rotate it as the game server re-mints it.
    ///
    /// Methods return null (or false) when a call fails. Pass a
    /// <see cref="TopCall"/> to learn why; <see cref="LastError"/> and
    /// <see cref="LastStatusCode"/> hold the same for whichever call finished
    /// last.
    /// </summary>
    public sealed class TopClient
    {
        private const int DefaultTimeoutSeconds = 15;

        public string BaseUrl { get; }
        public string Game { get; }

        /// <summary>
        /// The bearer value sent on every request — a game key or a player
        /// token. Assign the newest one; the client holds no copy elsewhere.
        /// </summary>
        public string Credential { get; set; }

        /// <summary>Seconds a request may take; 0 means no limit.</summary>
        public int TimeoutSeconds { get; set; }

        /// <summary>
        /// Set to true to send requests through the system proxy. Off by default,
        /// because the proxy a VPN client leaves behind often stalls them. A WebGL
        /// build always follows the browser.
        /// </summary>
        public static bool UseSystemProxy { get; set; }

        public string LastError { get; private set; }
        public int LastStatusCode { get; private set; }

        /// <summary>Set to false to silence the warnings this client logs.</summary>
        public bool LogFailures { get; set; }

        public TopClient(string baseUrl, string credential, string game, int timeoutSeconds = DefaultTimeoutSeconds)
        {
            if (string.IsNullOrWhiteSpace(baseUrl)) throw new ArgumentException("baseUrl is required", nameof(baseUrl));
            if (string.IsNullOrWhiteSpace(game)) throw new ArgumentException("game is required", nameof(game));

            BaseUrl = baseUrl.TrimEnd('/');
            Credential = credential;
            Game = game;
            TimeoutSeconds = timeoutSeconds;
            LogFailures = true;
        }

        // ═══════════════════════════════════════════════════════════
        //  Leaderboards
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// Create or update a ranking table. ttlSeconds gives a board its own
        /// lifetime, which is how daily, weekly and seasonal boards expire on
        /// schedule instead of needing a reset job.
        /// </summary>
        public Task<TopLeaderboard> SaveLeaderboardAsync(
            string id,
            string kind,
            string name = null,
            string direction = null,
            string season = null,
            int ttlSeconds = 0,
            string description = null,
            TopCall call = null)
        {
            var body = TopPayload.Object(
                TopPayload.String("id", id),
                TopPayload.String("name", name),
                TopPayload.String("kind", kind),
                TopPayload.String("direction", direction),
                TopPayload.String("season", season),
                TopPayload.String("description", description),
                ttlSeconds > 0 ? TopPayload.Number("ttl_seconds", ttlSeconds) : null);

            return RequestJson<TopLeaderboard>(UnityWebRequest.kHttpVerbPOST, Games($"/leaderboards"), body, call: call);
        }

        public Task<TopLeaderboard> GetLeaderboardAsync(string leaderboardId, TopCall call = null)
        {
            return RequestJson<TopLeaderboard>(UnityWebRequest.kHttpVerbGET, Games($"/leaderboards/{Escape(leaderboardId)}"), call: call);
        }

        public async Task<List<TopLeaderboard>> ListLeaderboardsAsync(TopCall call = null)
        {
            var response = await RequestJson<TopLeaderboardList>(UnityWebRequest.kHttpVerbGET, Games("/leaderboards"), call: call);
            return response?.leaderboards;
        }

        /// <summary>
        /// Report a measured value (score, accumulated currency, lap time) to a
        /// value leaderboard. streak and won are only counted when supplied.
        /// </summary>
        public Task<TopStanding> SubmitScoreAsync(
            string leaderboardId,
            string playerId,
            double value,
            string username = null,
            int? streak = null,
            bool? won = null,
            long playedAtUnix = 0,
            TopCall call = null)
        {
            var body = TopPayload.Object(
                TopPayload.String("player_id", playerId),
                TopPayload.Number("value", value),
                TopPayload.String("username", username),
                streak.HasValue ? TopPayload.Number("streak", streak.Value) : null,
                won.HasValue ? TopPayload.Bool("won", won.Value) : null,
                playedAtUnix > 0 ? TopPayload.Number("played_at", playedAtUnix) : null);

            return RequestJson<TopStanding>(UnityWebRequest.kHttpVerbPOST, Games($"/leaderboards/{Escape(leaderboardId)}/scores"), body, call: call);
        }

        /// <summary>
        /// Report the outcome of a match to an Elo leaderboard. The winner is
        /// one of players; pass none (or draw: true) for a draw.
        /// </summary>
        public Task<TopMatchOutcome> SubmitMatchAsync(
            string leaderboardId,
            IList<string> players,
            string winner = null,
            bool draw = false,
            int durationSeconds = 0,
            long playedAtUnix = 0,
            TopCall call = null)
        {
            if (players == null) throw new ArgumentNullException(nameof(players));

            var body = TopPayload.Object(
                TopPayload.Array("players", players),
                TopPayload.String("winner", winner),
                draw ? TopPayload.Bool("draw", true) : null,
                durationSeconds > 0 ? TopPayload.Number("duration", durationSeconds) : null,
                playedAtUnix > 0 ? TopPayload.Number("played_at", playedAtUnix) : null);

            return RequestJson<TopMatchOutcome>(UnityWebRequest.kHttpVerbPOST, Games($"/leaderboards/{Escape(leaderboardId)}/matches"), body, call: call);
        }

        public Task<TopRankings> GetRankingsAsync(string leaderboardId, int offset = 0, int limit = 50, TopCall call = null)
        {
            string path = Games($"/leaderboards/{Escape(leaderboardId)}/rankings?offset={offset}&limit={limit}");
            return RequestJson<TopRankings>(UnityWebRequest.kHttpVerbGET, path, call: call);
        }

        public Task<TopStanding> GetPlayerRankAsync(string leaderboardId, string playerId, TopCall call = null)
        {
            string path = Games($"/leaderboards/{Escape(leaderboardId)}/players/{Escape(playerId)}");
            return RequestJson<TopStanding>(UnityWebRequest.kHttpVerbGET, path, call: call);
        }

        /// <summary>Set the display name shown next to a player in rankings.</summary>
        public Task<bool> SetUsernameAsync(string leaderboardId, string playerId, string username, TopCall call = null)
        {
            string path = Games($"/leaderboards/{Escape(leaderboardId)}/players/{Escape(playerId)}/username");
            string body = TopPayload.Object(TopPayload.String("username", username));
            return RequestOk(UnityWebRequest.kHttpVerbPUT, path, body, call: call);
        }

        public Task<TopMatchHistory> GetMatchHistoryAsync(string leaderboardId, string playerId = null, int limit = 20, TopCall call = null)
        {
            string query = string.IsNullOrEmpty(playerId)
                ? $"limit={limit}"
                : $"player_id={Escape(playerId)}&limit={limit}";
            string path = Games($"/leaderboards/{Escape(leaderboardId)}/matches?{query}");
            return RequestJson<TopMatchHistory>(UnityWebRequest.kHttpVerbGET, path, call: call);
        }

        /// <summary>Clear values and counters while keeping the board definition.</summary>
        public Task<bool> ResetLeaderboardAsync(string leaderboardId, TopCall call = null)
        {
            return RequestOk(UnityWebRequest.kHttpVerbPOST, Games($"/leaderboards/{Escape(leaderboardId)}/reset"), "{}", call: call);
        }

        // ═══════════════════════════════════════════════════════════
        //  Matchmaking
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// Create or update a queue. leaderboardId names the Elo board ratings
        /// come from; when it is omitted the queue id is used.
        /// </summary>
        public Task<TopQueue> SaveQueueAsync(
            string queueId,
            int minPlayers,
            int maxPlayers,
            string leaderboardId = null,
            string name = null,
            int defaultWaitMs = 0,
            int defaultRatingRange = 0,
            int maxRatingRange = 0,
            TopCall call = null)
        {
            var body = TopPayload.Object(
                TopPayload.String("queue_id", queueId),
                TopPayload.String("name", name),
                TopPayload.String("leaderboard_id", leaderboardId),
                TopPayload.Number("min_players", minPlayers),
                TopPayload.Number("max_players", maxPlayers),
                defaultWaitMs > 0 ? TopPayload.Number("default_wait_ms", defaultWaitMs) : null,
                defaultRatingRange > 0 ? TopPayload.Number("default_rating_range", defaultRatingRange) : null,
                maxRatingRange > 0 ? TopPayload.Number("max_rating_range", maxRatingRange) : null);

            return RequestJson<TopQueue>(UnityWebRequest.kHttpVerbPOST, Games("/queues"), body, call: call);
        }

        public async Task<List<TopQueue>> ListQueuesAsync(TopCall call = null)
        {
            var response = await RequestJson<TopQueueList>(UnityWebRequest.kHttpVerbGET, Games("/queues"), call: call);
            return response?.queues;
        }

        public Task<TopQueueInfo> GetQueueAsync(string queueId, TopCall call = null)
        {
            return RequestJson<TopQueueInfo>(UnityWebRequest.kHttpVerbGET, Games($"/queues/{Escape(queueId)}"), call: call);
        }

        /// <summary>
        /// Start searching. Friends who must land in the same match all send the
        /// same partyId and partySize. Whoever knows a partyId can join the party,
        /// so make it random and share it with the members only.
        /// </summary>
        public Task<TopJoinResult> JoinQueueAsync(
            string queueId,
            string playerId,
            string username = null,
            int maxWaitMs = 0,
            int ratingRange = 0,
            string partyId = null,
            int partySize = 0,
            TopCall call = null)
        {
            var body = TopPayload.Object(
                TopPayload.String("player_id", playerId),
                TopPayload.String("username", username),
                maxWaitMs > 0 ? TopPayload.Number("max_wait_ms", maxWaitMs) : null,
                ratingRange > 0 ? TopPayload.Number("rating_range", ratingRange) : null,
                TopPayload.String("party_id", partyId),
                partySize > 0 ? TopPayload.Number("party_size", partySize) : null);

            return RequestJson<TopJoinResult>(UnityWebRequest.kHttpVerbPOST, Games($"/queues/{Escape(queueId)}/join"), body, call: call);
        }

        public Task<bool> LeaveQueueAsync(string queueId, string playerId, TopCall call = null)
        {
            string body = TopPayload.Object(TopPayload.String("player_id", playerId));
            return RequestOk(UnityWebRequest.kHttpVerbDELETE, Games($"/queues/{Escape(queueId)}/leave"), body, call: call);
        }

        /// <summary>
        /// Poll the player's matchmaking state. The service replies with the
        /// queue the player actually waits in, so no queue id is needed here. The
        /// match is null unless the status is "matched"; "idle" twice in a
        /// row after a join means the search is over; a single one can fall in the
        /// moment a match is being made.
        /// </summary>
        public async Task<TopMatchStatus> GetMatchStatusAsync(string playerId, TopCall call = null)
        {
            var status = await RequestJson<TopMatchStatus>(UnityWebRequest.kHttpVerbGET, Games($"/match-status?player_id={Escape(playerId)}"), call: call);
            if (status != null && status.status != "matched")
            {
                // JsonUtility fills an absent object with an empty one.
                status.match = null;
            }
            return status;
        }

        public Task<TopMatch> GetMatchAsync(string matchCode, TopCall call = null)
        {
            return RequestJson<TopMatch>(UnityWebRequest.kHttpVerbGET, Games($"/matches/{Escape(matchCode)}"), call: call);
        }

        public Task<TopQueueStats> GetQueueStatsAsync(string queueId, TopCall call = null)
        {
            return RequestJson<TopQueueStats>(UnityWebRequest.kHttpVerbGET, Games($"/queues/{Escape(queueId)}/stats"), call: call);
        }

        // ═══════════════════════════════════════════════════════════
        //  Transport
        // ═══════════════════════════════════════════════════════════

        private string Games(string suffix) => $"/v1/games/{Escape(Game)}{suffix}";

        private static string Escape(string value) => Uri.EscapeDataString(value ?? string.Empty);

        private async Task<T> RequestJson<T>(string method, string path, string body = null, TopCall call = null) where T : class
        {
            var reply = await SendAsync(method, path, body);
            T value = null;
            if (reply.Error == null)
            {
                try
                {
                    value = JsonUtility.FromJson<T>(reply.Text);
                }
                catch (Exception e)
                {
                    reply.Error = "malformed response: " + e.Message;
                }
            }

            Finish(reply, method, path, call);
            return reply.Error == null ? value : null;
        }

        private async Task<bool> RequestOk(string method, string path, string body = null, TopCall call = null)
        {
            var reply = await SendAsync(method, path, body);
            Finish(reply, method, path, call);
            return reply.Error == null;
        }

        /// <summary>
        /// Publishes how a request ended. It is the only place that does, so a
        /// request still in flight never clears or half-writes another's error.
        /// </summary>
        private void Finish(Reply reply, string method, string path, TopCall call)
        {
            LastError = reply.Error;
            LastStatusCode = reply.StatusCode;
            if (call != null)
            {
                call.Error = reply.Error;
                call.StatusCode = reply.StatusCode;
            }

            if (reply.Error != null && LogFailures)
            {
                // The credential is never logged; only the service's own message.
                Debug.LogWarning($"[Top] {method} {BaseUrl}{path} failed ({reply.StatusCode}): {reply.Error}");
            }
        }

        private async Task<Reply> SendAsync(string method, string path, string body)
        {
            string credential = Credential;
            if (string.IsNullOrEmpty(credential))
            {
                return new Reply { Error = "no credential" };
            }

            var reply = await TransportAsync(method, BaseUrl + path, credential, body);
            if (reply.Error != null)
            {
                return reply;
            }

            if (reply.StatusCode < 200 || reply.StatusCode > 299)
            {
                reply.Error = ReadError(reply.Text) ?? "request failed with status " + reply.StatusCode;
            }
            else if (string.IsNullOrEmpty(reply.Text) || !reply.Text.TrimStart().StartsWith("{", StringComparison.Ordinal))
            {
                // Top answers every call with a JSON object. Anything else came from
                // something in between, such as a Wi-Fi sign-in page.
                reply.Error = "the answer is not a Top response";
            }
            return reply;
        }

        private static string ReadError(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            try
            {
                var parsed = JsonUtility.FromJson<TopErrorResponse>(text);
                return parsed == null || string.IsNullOrEmpty(parsed.error) ? null : parsed.error;
            }
            catch
            {
                return null; // Not a JSON error body.
            }
        }

        private struct Reply
        {
            public int StatusCode;
            public string Text;
            public string Error;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        // A browser build has no sockets, so the browser sends the request.
        private Task<Reply> TransportAsync(string method, string url, string credential, string body)
        {
            var done = new TaskCompletionSource<Reply>();
            var request = new UnityWebRequest(url, method);
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = Math.Max(0, TimeoutSeconds);
            request.SetRequestHeader("Accept", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + credential);

            // The completed event works in every Unity version; awaiting the
            // operation itself needs 2023.1.
            request.SendWebRequest().completed += _ =>
            {
                var reply = new Reply { StatusCode = (int) request.responseCode };
                if (request.result == UnityWebRequest.Result.Success || request.result == UnityWebRequest.Result.ProtocolError)
                {
                    reply.Text = request.downloadHandler.text;
                }
                else
                {
                    reply.Error = string.IsNullOrEmpty(request.error) ? "request failed" : request.error;
                }
                request.Dispose();
                done.SetResult(reply);
            };
            return done.Task;
        }
#else
        // UnityWebRequest cannot bypass the system proxy, which VPN clients on
        // Windows set and which then adds seconds to a request or hangs it.
        private static readonly Lazy<HttpClient> DirectHttp = new Lazy<HttpClient>(() => CreateHttp(false));
        private static readonly Lazy<HttpClient> ProxiedHttp = new Lazy<HttpClient>(() => CreateHttp(true));

        private static HttpClient CreateHttp(bool useProxy)
        {
            return new HttpClient(new HttpClientHandler { UseProxy = useProxy })
            {
                // Each request carries its own deadline.
                Timeout = System.Threading.Timeout.InfiniteTimeSpan
            };
        }

        private async Task<Reply> TransportAsync(string method, string url, string credential, string body)
        {
            using (var deadline = new CancellationTokenSource())
            using (var request = new HttpRequestMessage(new HttpMethod(method), url))
            {
                if (TimeoutSeconds > 0)
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));
                }
                request.Headers.TryAddWithoutValidation("Accept", "application/json");
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + credential);
                if (body != null)
                {
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                }

                try
                {
                    var http = UseSystemProxy ? ProxiedHttp.Value : DirectHttp.Value;
                    using (var response = await http.SendAsync(request, deadline.Token).ConfigureAwait(false))
                    {
                        return new Reply
                        {
                            StatusCode = (int) response.StatusCode,
                            Text = await response.Content.ReadAsStringAsync().ConfigureAwait(false)
                        };
                    }
                }
                catch (OperationCanceledException)
                {
                    return new Reply { Error = "request timeout" };
                }
                catch (Exception e)
                {
                    return new Reply { Error = (e.InnerException ?? e).Message };
                }
            }
        }
#endif
    }

    /// <summary>
    /// How one call ended. Pass one to a method when several calls run at the
    /// same time, because <see cref="TopClient.LastError"/> only knows the call
    /// that finished last.
    /// </summary>
    public sealed class TopCall
    {
        /// <summary>The service's own message, or null when the call succeeded.</summary>
        public string Error { get; internal set; }

        /// <summary>The HTTP status, or 0 when no answer arrived.</summary>
        public int StatusCode { get; internal set; }
    }

    [Serializable]
    internal class TopLeaderboardList
    {
        public List<TopLeaderboard> leaderboards = new List<TopLeaderboard>();
    }

    [Serializable]
    internal class TopQueueList
    {
        public List<TopQueue> queues = new List<TopQueue>();
    }
}
