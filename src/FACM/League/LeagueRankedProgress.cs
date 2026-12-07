using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using FACM.Services;

namespace FACM.League
{
    // Per-client lifetime, bounded and account scoped. A settlement receipt never supplies account identity.
    internal sealed class LeagueRankedProgress
    {
        internal const string Solo = "RANKED_SOLO_5x5";
        internal const string Flex = "RANKED_FLEX_SR";
        private const int Window = 8;
        private const int ScopeCapacity = 8;
        private const int ReceiptCapacity = 4 * Window;
        private static readonly long RetentionTicks = 7L * 24 * 60 * 60 * Stopwatch.Frequency;
        private readonly Func<long> _timestamp;
        private readonly object _sync = new object();
        private readonly Dictionary<Tuple<string, string, string>, Bucket> _samples =
            new Dictionary<Tuple<string, string, string>, Bucket>();
        private readonly List<Tuple<string, string, string>> _scopeOrder = new List<Tuple<string, string, string>>();

        internal LeagueRankedProgress(Func<long> timestamp = null)
        {
            // The receipts are only retained for this client lifetime. Wall clock changes
            // must not delete or resurrect its already verified observation windows.
            _timestamp = timestamp ?? Stopwatch.GetTimestamp;
        }

        private sealed class Bucket
        {
            internal string Tier;
            internal readonly List<Sample> Rows = new List<Sample>();
            internal readonly Queue<long> VerifiedReceiptIds = new Queue<long>();
        }

        private sealed class Sample
        {
            internal long GameId;
            internal int Delta;
            internal long Tick;
        }

        private sealed class Estimate
        {
            internal int Wins, Losses;
            internal double Center, Low, High;
            internal bool EnoughEvidence => Wins >= 3 && Losses >= 3;
        }

        internal static string Queue(int queueId)
        {
            return queueId == 420 ? Solo : queueId == 440 ? Flex : null;
        }

        internal static string QueueLabel(string queue)
        {
            var key = queue == Solo ? LeaguePresenceUiTextKeys.RankedQueueSolo : LeaguePresenceUiTextKeys.RankedQueueFlex;
            return LeaguePresenceText.Get(null, key);
        }

        internal static bool ReceiptMatches(LeagueEndOfGameSummary game, LeagueLpChangeNotice receipt)
        {
            if (game == null || !game.Available || game.GameId <= 0 || receipt?.Available != true ||
                receipt.GameId != game.GameId || (game.QueueType != Solo && game.QueueType != Flex) ||
                receipt.QueueType != game.QueueType) return false;
            return game.QueueId == 0 || Queue(game.QueueId) == receipt.QueueType;
        }

        internal void Record(string platform, string account, LeagueEndOfGameSummary game, LeagueLpChangeNotice receipt)
        {
            if (platform == null || string.IsNullOrEmpty(account) || !ReceiptMatches(game, receipt) ||
                !IsRankedTier(receipt.Tier)) return;
            var key = Tuple.Create(platform, account, receipt.QueueType);
            var valid = IsSample(game, receipt);
            // Only a verified win can establish a promotion, or a verified loss a demotion.
            // The exact receipt remains displayable even if it cannot reset the model's evidence.
            var transition = receipt.Promoted != receipt.Demoted && IsOrdinarySettlement(receipt) &&
                game.RankedResultWon == receipt.Promoted;
            if (!valid && !transition) return;
            lock (_sync)
            {
                var now = _timestamp();
                if (!_samples.TryGetValue(key, out var bucket))
                {
                    if (!valid) return;
                    if (_samples.Count == ScopeCapacity)
                    {
                        _samples.Remove(_scopeOrder[0]);
                        _scopeOrder.RemoveAt(0);
                    }
                    bucket = new Bucket { Tier = receipt.Tier };
                    _samples.Add(key, bucket);
                }
                // An already accepted receipt cannot reset the model after a promotion or demotion.
                if (bucket.VerifiedReceiptIds.Contains(game.GameId)) return;
                bucket.VerifiedReceiptIds.Enqueue(game.GameId);
                if (bucket.VerifiedReceiptIds.Count > ReceiptCapacity) bucket.VerifiedReceiptIds.Dequeue();
                var rows = bucket.Rows;
                if (bucket.Tier != receipt.Tier)
                {
                    rows.Clear();
                    bucket.Tier = receipt.Tier;
                }
                if (!valid) return;
                rows.RemoveAll(sample => !WithinRetention(sample, now));
                if (rows.Any(sample => sample.GameId == game.GameId)) return;
                _scopeOrder.Remove(key);
                _scopeOrder.Add(key);
                rows.Add(new Sample { GameId = game.GameId, Delta = receipt.LeaguePointsDelta, Tick = now });
                if (rows.Count > 2 * Window) rows.RemoveAt(0);
            }
        }

        internal string Describe(string platform, string account, string queue, string tier, bool showEmpty)
        {
            Sample[] rows;
            lock (_sync)
            {
                if (platform == null || string.IsNullOrEmpty(account) || tier == null ||
                    !_samples.TryGetValue(Tuple.Create(platform, account, queue), out var bucket) || bucket.Tier != tier)
                    return showEmpty ? LeagueQueueText.Format(UiTextKeys.LeagueRankedProgressInsufficient, 0, 0) : null;
                var now = _timestamp();
                rows = bucket.Rows.Where(sample => WithinRetention(sample, now)).ToArray();
            }
            if (rows.Length == 0 && !showEmpty) return null;
            var current = Summarize(rows.Skip(Math.Max(0, rows.Length - Window)));
            if (!current.EnoughEvidence)
                return LeagueQueueText.Format(UiTextKeys.LeagueRankedProgressInsufficient, current.Wins, current.Losses);
            var text = LeagueQueueText.Format(UiTextKeys.LeagueRankedProgressEstimate,
                Signed(current.Center), Signed(current.Low), Signed(current.High), current.Wins, current.Losses);
            var previous = Summarize(rows.Take(Math.Max(0, rows.Length - Window)));
            if (previous.EnoughEvidence)
            {
                var low = current.Low - previous.High;
                var high = current.High - previous.Low;
                text += " · " + LeagueQueueText.Format(UiTextKeys.LeagueRankedProgressMovement,
                    Signed(current.Center - previous.Center), Signed(low), Signed(high));
            }
            return text;
        }

        private static bool WithinRetention(Sample sample, long now) =>
            now >= sample.Tick && unchecked((ulong)now - (ulong)sample.Tick) < (ulong)RetentionTicks;

        private static bool IsSample(LeagueEndOfGameSummary game, LeagueLpChangeNotice receipt)
        {
            var delta = receipt.LeaguePointsDelta;
            if (!game.RankedResultWon.HasValue || (delta > 0) != game.RankedResultWon.Value ||
                delta == 0 || Math.Abs((long)delta) >= 100 || !receipt.LeaguePoints.HasValue ||
                receipt.Promoted || receipt.Demoted || !IsOrdinarySettlement(receipt)) return false;
            var after = (long)receipt.LeaguePoints.Value;
            var before = after - delta;
            if (before <= 0 || after <= 0) return false;
            return IsApexTier(receipt.Tier) || before < 100 && after < 100 &&
                (receipt.Division == "I" || receipt.Division == "II" || receipt.Division == "III" || receipt.Division == "IV");
        }

        private static bool IsOrdinarySettlement(LeagueLpChangeNotice receipt) =>
            !receipt.InOrUnknownMiniseries && receipt.ProvisionalGamesRemaining == 0 &&
            receipt.AfkPenalty == 0 && receipt.Consolation == 0 &&
            (receipt.Reason == null || (!receipt.Reason.StartsWith("MINISERIES_", StringComparison.Ordinal) &&
                !receipt.Reason.StartsWith("LEAGUE_POINTS_UPDATE_SKIPPED_", StringComparison.Ordinal)));

        private static bool IsRankedTier(string tier)
        {
            switch (tier)
            {
                case "MASTER": case "GRANDMASTER": case "CHALLENGER":
                case "IRON": case "BRONZE": case "SILVER": case "GOLD":
                case "PLATINUM": case "EMERALD": case "DIAMOND":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsApexTier(string tier)
        {
            return tier == "MASTER" || tier == "GRANDMASTER" || tier == "CHALLENGER";
        }

        private static Estimate Summarize(IEnumerable<Sample> rows)
        {
            var values = rows.Select(sample => sample.Delta).ToArray();
            var wins = values.Where(delta => delta > 0).OrderBy(delta => delta).ToArray();
            var losses = values.Where(delta => delta < 0).Select(delta => -delta).OrderBy(delta => delta).ToArray();
            var result = new Estimate { Wins = wins.Length, Losses = losses.Length };
            if (result.EnoughEvidence)
            {
                result.Center = Quantile(wins, 0.5) - Quantile(losses, 0.5);
                result.Low = Quantile(wins, 0.25) - Quantile(losses, 0.75);
                result.High = Quantile(wins, 0.75) - Quantile(losses, 0.25);
            }
            return result;
        }

        private static double Quantile(int[] ordered, double fraction)
        {
            var index = (ordered.Length - 1) * fraction;
            var lower = (int)index;
            return ordered[lower] + (ordered[(int)Math.Ceiling(index)] - ordered[lower]) * (index - lower);
        }

        private static string Signed(double value)
        {
            return value.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture);
        }
    }
}
