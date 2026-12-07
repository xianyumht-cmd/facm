using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueMatchHistoryExport
    {
        private const int MaximumParticipants = 30;

        internal static bool CanExport(LeagueEncounterMatchDetailResult detail)
        {
            return detail != null && detail.Status == LeagueEncounterMatchDetailStatus.Ready &&
                detail.Match != null && detail.Match.GameId > 0 && detail.Participants != null &&
                detail.Participants.Count > 0 && detail.Participants.Count <= MaximumParticipants &&
                detail.Participants.All(p => p != null && p.ParticipantId > 0) &&
                detail.Participants.Select(p => p.ParticipantId).Distinct().Count() == detail.Participants.Count;
        }

        private static LeaguePlayerMatchParticipant SharePlayer(LeagueEncounterMatchDetailResult detail)
        {
            if (!CanExport(detail) || !detail.Match.ParticipantResolved) return null;
            var selected = detail.Participants.Where(p => p.IsTarget).ToArray();
            return selected.Length == 1 && selected[0].ParticipantId == detail.Match.ParticipantId &&
                selected[0].ChampionId > 0 && selected[0].ChampionId == detail.Match.ChampionId ? selected[0] : null;
        }

        internal static bool CanShare(LeagueEncounterMatchDetailResult detail)
        {
            return SharePlayer(detail) != null;
        }

        private static int? Known(int value, bool available)
        {
            return available && value >= 0 ? (int?)value : null;
        }

        private static string ChampionName(LeagueEncounterMatchDetailResult detail, int championId)
        {
            string name;
            return championId > 0 && detail.ChampionNames != null &&
                detail.ChampionNames.TryGetValue(championId, out name) && !string.IsNullOrWhiteSpace(name) &&
                name.Length <= 80 && !name.Any(char.IsControl) ? name : null;
        }

        private static string Mode(string value)
        {
            return !string.IsNullOrEmpty(value) && value.Length <= 32 &&
                value.All(c => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_') ? value : null;
        }

        internal static string Serialize(LeagueEncounterMatchDetailResult detail)
        {
            if (!CanExport(detail)) throw new ArgumentException("Match detail is unavailable.", nameof(detail));
            var match = detail.Match;
            var target = SharePlayer(detail);
            var cherry = LeagueCherryTeams.IsCherry(match.GameMode);
            return new JavaScriptSerializer().Serialize(new
            {
                schema = "ggman-match-detail",
                version = 1,
                gameId = match.GameId.ToString(CultureInfo.InvariantCulture),
                source = match.DataSource.ToString(),
                playedAtUnixMs = match.GameCreationEpochMs > 0 && match.GameCreationEpochMs <= 253402300799999L
                    ? (long?)match.GameCreationEpochMs : null,
                durationSeconds = match.GameDurationSeconds > 0 ? (int?)match.GameDurationSeconds : null,
                mode = Mode(match.GameMode),
                queueId = match.QueueId > 0 ? (int?)match.QueueId : null,
                mapId = match.MapId > 0 ? (int?)match.MapId : null,
                selectedParticipant = target == null ? (int?)null : target.ParticipantId,
                selectedOutcome = target == null ? null :
                    LeaguePlayerHistoryAnalysis.Outcome(match).ToString().ToLowerInvariant(),
                participants = detail.Participants.Select(p => new
                {
                    participantId = p.ParticipantId,
                    teamId = p.TeamId > 0 ? (int?)p.TeamId : null,
                    subteamId = cherry && p.PlayerSubteamId > 0 ? p.PlayerSubteamId : null,
                    placement = cherry ? LeagueCherryTeams.ValidPlacement(p.SubteamPlacement) : null,
                    championId = p.ChampionId > 0 ? (int?)p.ChampionId : null,
                    champion = ChampionName(detail, p.ChampionId),
                    kills = Known(p.Kills, p.HasScoreInputs),
                    deaths = Known(p.Deaths, p.HasScoreInputs),
                    assists = Known(p.Assists, p.HasScoreInputs),
                    damage = Known(p.DamageToChampions, p.DamageAvailable),
                    gold = Known(p.GoldEarned, p.GoldAvailable),
                    cs = Known(p.CreepScore, p.CreepScoreAvailable)
                }).ToArray()
            });
        }

        internal static string SerializeCsv(LeagueEncounterMatchDetailResult detail)
        {
            if (!CanExport(detail)) throw new ArgumentException("Match detail is unavailable.", nameof(detail));
            var match = detail.Match;
            var target = SharePlayer(detail);
            var arena = LeagueCherryTeams.IsCherry(match.GameMode);
            var csv = new StringBuilder("game_id,source,played_at_unix_ms,duration_seconds,mode,queue_id,map_id,participant_id,team_id,subteam_id,placement,champion_id,champion,selected,selected_outcome,kills,deaths,assists,damage,gold,cs\r\n");
            foreach (var p in detail.Participants)
            {
                var selected = ReferenceEquals(p, target);
                var columns = new object[]
                {
                    match.GameId, match.DataSource,
                    match.GameCreationEpochMs > 0 && match.GameCreationEpochMs <= 253402300799999L ? (long?)match.GameCreationEpochMs : null,
                    Known(match.GameDurationSeconds, match.GameDurationSeconds > 0), Mode(match.GameMode),
                    Known(match.QueueId, match.QueueId > 0), Known(match.MapId, match.MapId > 0), p.ParticipantId,
                    Known(p.TeamId, p.TeamId > 0), arena && p.PlayerSubteamId > 0 ? p.PlayerSubteamId : null,
                    arena ? LeagueCherryTeams.ValidPlacement(p.SubteamPlacement) : null,
                    Known(p.ChampionId, p.ChampionId > 0), ChampionName(detail, p.ChampionId),
                    target == null ? null : selected ? "true" : "false",
                    selected ? LeaguePlayerHistoryAnalysis.Outcome(match).ToString().ToLowerInvariant() : null,
                    Known(p.Kills, p.HasScoreInputs), Known(p.Deaths, p.HasScoreInputs), Known(p.Assists, p.HasScoreInputs),
                    Known(p.DamageToChampions, p.DamageAvailable), Known(p.GoldEarned, p.GoldAvailable),
                    Known(p.CreepScore, p.CreepScoreAvailable)
                };
                csv.Append(string.Join(",", columns.Select(CsvCell))).Append("\r\n");
            }
            return csv.ToString();
        }

        private static string CsvCell(object value)
        {
            if (value == null) return string.Empty;
            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (!(value is string)) return text;
            var leading = text.TrimStart();
            // A champion label may contain punctuation; quote it and neutralize spreadsheet formulas.
            if (leading.Length != 0 && "=+-@".IndexOf(leading[0]) >= 0) text = "'" + text; // ui-text-contract: allow (CSV protocol escaping, not display copy)
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        internal static void RenderPng(Stream stream, LeagueEncounterMatchDetailResult detail, Func<string, string> text)
        {
            var player = SharePlayer(detail);
            if (player == null) throw new ArgumentException("Match player is unavailable.", nameof(detail));
            var match = detail.Match;
            var champion = ChampionName(detail, player.ChampionId) ??
                text(UiTextKeys.LeaguePlayerChampion) + " #" + player.ChampionId.ToString(CultureInfo.InvariantCulture);
            var outcome = LeaguePlayerHistoryAnalysis.Outcome(match);
            var outcomeKey = outcome == LeagueHistoryOutcome.Win ? UiTextKeys.LeaguePlayerWin :
                outcome == LeagueHistoryOutcome.Loss ? UiTextKeys.LeaguePlayerLoss :
                outcome == LeagueHistoryOutcome.Remake ? UiTextKeys.LeaguePlayerRemake :
                outcome == LeagueHistoryOutcome.Abort ? UiTextKeys.LeaguePlayerAbort : UiTextKeys.LeaguePlayerUnknown;
            var placement = LeagueCherryTeams.IsCherry(match.GameMode)
                ? LeagueCherryTeams.ValidPlacement(player.SubteamPlacement) : null;
            var mode = Mode(match.GameMode);
            var duration = TimeSpan.FromSeconds(Math.Max(0, match.GameDurationSeconds));
            var subtitle = string.Join("  ·  ", new[]
            {
                mode, text(outcomeKey),
                placement.HasValue ? "#" + placement.Value.ToString(CultureInfo.InvariantCulture) : null,
                match.GameDurationSeconds > 0 ? ((int)duration.TotalMinutes).ToString(CultureInfo.InvariantCulture) +
                    ":" + duration.Seconds.ToString("D2", CultureInfo.InvariantCulture) : null
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
            var hasKda = player.HasScoreInputs && player.Kills >= 0 && player.Deaths >= 0 && player.Assists >= 0;
            var values = new[]
            {
                hasKda ? string.Format(CultureInfo.InvariantCulture, "{0} / {1} / {2}", player.Kills,
                    player.Deaths, player.Assists) : "—",
                FormatCount(Known(player.DamageToChampions, player.DamageAvailable)),
                FormatCount(Known(player.GoldEarned, player.GoldAvailable)),
                FormatCount(Known(player.CreepScore, player.CreepScoreAvailable))
            };
            var labels = new[] { "K/D/A", text(LeagueEfficiencyUiTextKeys.DynamicEncounterScoreboardDamage),
                text(LeagueEfficiencyUiTextKeys.DynamicEncounterScoreboardGold),
                text(LeagueEfficiencyUiTextKeys.DynamicEncounterScoreboardCs) };

            using (var bitmap = new Bitmap(960, 316))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var title = new Font("Microsoft YaHei UI", 42, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var number = new Font("Microsoft YaHei UI", 26, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var label = new Font("Microsoft YaHei UI", 19, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var background = new SolidBrush(Color.FromArgb(22, 37, 58)))
            using (var foreground = new SolidBrush(Color.FromArgb(241, 248, 255)))
            using (var muted = new SolidBrush(Color.FromArgb(174, 199, 221)))
            using (var accent = new SolidBrush(Color.FromArgb(80, 231, 213)))
            using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap })
            {
                graphics.Clear(Color.FromArgb(12, 23, 39));
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                graphics.FillRectangle(accent, 36, 30, 8, 116);
                graphics.DrawString(champion, title, foreground, new RectangleF(60, 40, 864, 60), format);
                graphics.DrawString(subtitle, label, muted, new RectangleF(61, 111, 864, 30), format);
                for (var i = 0; i < values.Length; i++)
                {
                    var x = 36 + i * 226;
                    graphics.FillRectangle(background, x, 179, 210, 106);
                    graphics.DrawString(labels[i], label, muted, new RectangleF(x + 14, 194, 181, 28), format);
                    graphics.DrawString(values[i], number, foreground, new RectangleF(x + 14, 229, 181, 42), format);
                }
                bitmap.Save(stream, ImageFormat.Png);
            }
        }

        private static string FormatCount(int? value)
        {
            return value.HasValue ? value.Value.ToString("N0", CultureInfo.InvariantCulture) : "—";
        }

        internal static async Task<string> SaveAsync(IWin32Window owner, LeagueEncounterMatchDetailResult detail,
            bool png, Func<bool> isCurrent, Func<string, string> text)
        {
            try
            {
                if (!isCurrent() || (png ? !CanShare(detail) : !CanExport(detail))) return "unavailable";
                string path;
                using (var dialog = new SaveFileDialog
                {
                    Filter = png ? "PNG|*.png" : "JSON|*.json|CSV|*.csv",
                    DefaultExt = png ? "png" : string.Empty, AddExtension = true, OverwritePrompt = true,
                    RestoreDirectory = true, Title = text(png ? UiTextKeys.LeagueMatchShareImage : UiTextKeys.LeagueMatchExport),
                    FileName = png ? "GGman-match-card.png" :
                        "GGman-match-" + detail.Match.GameId.ToString(CultureInfo.InvariantCulture)
                })
                {
                    if (dialog.ShowDialog(owner) != DialogResult.OK) return "canceled";
                    path = dialog.FileName;
                }
                return await WriteAsync(path, detail, png, isCurrent, text);
            }
            catch (Exception exception)
            {
                AppLog.Info("Match history save dialog failed: " + exception.GetType().Name);
                return "failed";
            }
        }

        internal static async Task<string> WriteAsync(string path, LeagueEncounterMatchDetailResult detail,
            bool png, Func<bool> isCurrent, Func<string, string> text)
        {
            string stage = null;
            var staged = false;
            try
            {
                if (!isCurrent()) return "unavailable";
                var extension = Path.GetExtension(path);
                var csv = !png && string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase);
                if (!csv && !string.Equals(extension, png ? ".png" : ".json", StringComparison.OrdinalIgnoreCase))
                    return "failed";
                var replace = File.Exists(path);
                stage = Path.Combine(Path.GetDirectoryName(path), ".ggman-" + Guid.NewGuid().ToString("N") + ".tmp");
                var labels = png ? new[] { UiTextKeys.LeaguePlayerChampion, UiTextKeys.LeaguePlayerWin,
                    UiTextKeys.LeaguePlayerLoss, UiTextKeys.LeaguePlayerAbort, UiTextKeys.LeaguePlayerRemake,
                    UiTextKeys.LeaguePlayerUnknown, LeagueEfficiencyUiTextKeys.DynamicEncounterScoreboardDamage,
                    LeagueEfficiencyUiTextKeys.DynamicEncounterScoreboardGold, LeagueEfficiencyUiTextKeys.DynamicEncounterScoreboardCs }
                    .ToDictionary(key => key, key =>
                    {
                        var label = text(key);
                        return string.IsNullOrWhiteSpace(label) ? LeagueEfficiencyText.Get(null, key) : label;
                    }) : null;
                await Task.Run(() =>
                {
                    using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                        4096, FileOptions.WriteThrough))
                    {
                        staged = true;
                        if (png) RenderPng(stream, detail, key => labels[key]);
                        else if (csv)
                        {
                            using (var writer = new StreamWriter(stream, new UTF8Encoding(true), 4096, leaveOpen: true))
                                writer.Write(SerializeCsv(detail));
                        }
                        else
                        {
                            var data = Encoding.UTF8.GetBytes(Serialize(detail));
                            stream.Write(data, 0, data.Length);
                        }
                        stream.Flush(true);
                    }
                });
                if (!isCurrent()) return "unavailable";
                if (replace) File.Replace(stage, path, null);
                else File.Move(stage, path);
                staged = false;
                return "saved";
            }
            catch (Exception exception)
            {
                AppLog.Info("Match history export failed: " + exception.GetType().Name);
                return "failed";
            }
            finally
            {
                if (staged)
                {
                    try { File.Delete(stage); }
                    catch (IOException exception) { AppLog.Info("Match export cleanup failed: " + exception.GetType().Name); }
                    catch (UnauthorizedAccessException exception)
                    { AppLog.Info("Match export cleanup failed: " + exception.GetType().Name); }
                }
            }
        }
    }
}
