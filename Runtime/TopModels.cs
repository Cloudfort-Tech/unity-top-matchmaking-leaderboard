using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cloudfort.Top
{
    /// <summary>
    /// Value kinds a leaderboard can rank by. The kind decides how a reported
    /// result becomes the stored value, so any genre can pick its own model.
    /// </summary>
    public static class TopKind
    {
        public const string Elo = "elo";
        public const string HighScore = "high_score";
        public const string Sum = "sum";
        public const string Latest = "latest";
        public const string TimeBest = "time_best";
    }

    public static class TopDirection
    {
        public const string Higher = "higher";
        public const string Lower = "lower";
    }

    /// <summary>Definition of one ranking table.</summary>
    [Serializable]
    public class TopLeaderboard
    {
        public string id;
        public string game;
        public string name;
        public string description;
        public string kind;
        public string direction;
        public string season;
        public int ttl_seconds;
        public string created_at;
        public string updated_at;
    }

    /// <summary>One player's row in a ranking page.</summary>
    [Serializable]
    public class TopEntry
    {
        public string player_id;
        public string username;
        public double value;
        public int rank;
        public string tier;
        public int wins;
        public int losses;
        public int draws;
        public int streak;
        public int best_streak;
        public int games;
        public string updated_at;
    }

    /// <summary>A page of rankings.</summary>
    [Serializable]
    public class TopRankings
    {
        public string leaderboard_id;
        public string game;
        public string kind;
        public string direction;
        public string season;
        public List<TopEntry> entries;
        public int total;
        public int page;
        public int page_size;
    }

    /// <summary>One player's standing, returned by rank lookups and score reports.</summary>
    [Serializable]
    public class TopStanding
    {
        public string leaderboard_id;
        public string game;
        public string kind;
        public string player_id;
        public string username;
        public int rank;
        public double value;
        public int total_players;
        public double percentile;
        public string tier;
        public int wins;
        public int losses;
        public int draws;
        public int streak;
        public int best_streak;
        public int games;
    }

    /// <summary>Definition of one matchmaking queue.</summary>
    [Serializable]
    public class TopQueue
    {
        public string queue_id;
        public string game;
        public string name;
        public string leaderboard_id;
        public int min_players;
        public int max_players;
        public int default_wait_ms;
        public int default_rating_range;
        public int max_rating_range;
        public string created_at;
    }

    /// <summary>Answer of a join request.</summary>
    [Serializable]
    public class TopJoinResult
    {
        public string status;
        public string queue_id;
        public long position;
        public long queue_size;
        public int estimated_wait_ms;
    }

    /// <summary>Answer of a status poll: waiting, matched, or idle.</summary>
    [Serializable]
    public class TopMatchStatus
    {
        public string status;
        public string queue_id;
        public int position;
        public int queue_size;
        public long wait_ms;
        public TopMatch match;
    }

    /// <summary>
    /// A found match. Code is the identifier a game hands to its realtime
    /// layer, so no second room id has to be invented.
    /// </summary>
    [Serializable]
    public class TopMatch
    {
        public string code;
        public string game;
        public string queue_id;
        public List<string> players;

        /// <summary>
        /// One entry per player, empty for a solo search. Players with the same
        /// value belong together. With a player token only your own party's id is
        /// real; the others read other-party-1, other-party-2 and so on.
        /// </summary>
        public List<string> party_ids;
        public double avg_rating;
        public long wait_ms;
        public string created_at;
        public string expires_at;
    }

    /// <summary>New values of every participant after an Elo match was applied.</summary>
    [Serializable]
    public class TopRating
    {
        public string player_id;
        public double value;
    }

    [Serializable]
    public class TopMatchOutcome
    {
        public string leaderboard_id;
        public string game;
        public List<TopRating> ratings;
    }

    /// <summary>A queue definition together with how many players wait now.</summary>
    [Serializable]
    public class TopQueueInfo
    {
        public TopQueue config;
        public long queue_depth;
    }

    /// <summary>Queue activity over the last hour.</summary>
    [Serializable]
    public class TopQueueStats
    {
        public string game;
        public string queue_id;
        public long current_depth;
        public string window;
        public double avg_wait_ms;
        public long max_wait_ms;
        public int matches_last_hour;
    }

    /// <summary>One recorded match result.</summary>
    [Serializable]
    public class TopMatchResult
    {
        public string leaderboard_id;
        public string game;
        public List<string> players;
        public string winner;
        public int duration;
        public string timestamp;
    }

    [Serializable]
    public class TopMatchHistory
    {
        public string leaderboard_id;
        public string game;
        public List<TopMatchResult> matches;
        public int total;
    }

    [Serializable]
    public class TopErrorResponse
    {
        public string error;
    }
}
