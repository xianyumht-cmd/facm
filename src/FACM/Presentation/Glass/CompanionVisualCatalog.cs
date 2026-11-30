using System;
using System.Collections.Generic;
using System.Linq;
using FACM.League;
using FACM.Mayhem;

namespace FACM.Presentation.Glass
{
    // Guide results are fully enriched before controller publication and are
    // retained by reference in snapshot.Clone(). Build rows are independently
    // cloned/reordered for revealed counters and must be compared every update.
    internal sealed class CompanionVisualCatalog
    {
        private int _championId;
        private bool _initialized;
        private MayhemChampionResult _guide;
        private Dictionary<string, string> _guideReferences = new Dictionary<string, string>(StringComparer.Ordinal);
        private Dictionary<string, string> _buildReferences = new Dictionary<string, string>(StringComparer.Ordinal);

        internal MayhemAugmentRow[] AugmentRows { get; private set; } = Array.Empty<MayhemAugmentRow>();

        internal bool Update(int championId, MayhemChampionResult guide, LeagueBuildRecommendation recommendation)
        {
            var changed = !_initialized || championId != _championId;
            _initialized = true;
            _championId = championId;
            if (!ReferenceEquals(_guide, guide))
            {
                _guide = guide;
                AugmentRows = guide == null || guide.AugmentRows == null ?
                    Array.Empty<MayhemAugmentRow>() : guide.AugmentRows.Where(row => row != null).Take(512).ToArray();
                var nextGuide = new Dictionary<string, string>(StringComparer.Ordinal);
                for (var i = 0; i < AugmentRows.Length; i++)
                    if (!string.IsNullOrWhiteSpace(AugmentRows[i].IconUrl))
                        nextGuide.Add("augment:" + i, AugmentRows[i].IconUrl);
                changed |= !SameReferences(_guideReferences, nextGuide);
                _guideReferences = nextGuide;
            }

            var nextBuild = new Dictionary<string, string>(StringComparer.Ordinal);
            if (recommendation != null && recommendation.Rows != null)
            {
                var rows = recommendation.Rows;
                for (var i = 0; i < Math.Min(30, rows.Count); i++)
                {
                    var references = rows[i] == null ? null : rows[i].IconReferences;
                    if (references == null) continue;
                    for (var j = 0; j < Math.Min(9, references.Count); j++)
                        if (!string.IsNullOrWhiteSpace(references[j]))
                            nextBuild.Add("build:" + i + ":" + j, references[j]);
                }
            }
            if (!SameReferences(_buildReferences, nextBuild))
            {
                changed = true;
                _buildReferences = nextBuild;
            }
            return changed;
        }

        internal bool TryGetReference(string key, out string reference)
        {
            return _buildReferences.TryGetValue(key, out reference) ||
                _guideReferences.TryGetValue(key, out reference);
        }

        private static bool SameReferences(Dictionary<string, string> left, Dictionary<string, string> right)
        {
            if (left.Count != right.Count) return false;
            foreach (var item in right)
            {
                string existing;
                if (!left.TryGetValue(item.Key, out existing) ||
                    !string.Equals(existing, item.Value, StringComparison.Ordinal)) return false;
            }
            return true;
        }

        internal static void ValidateForSmokeTest()
        {
            var catalog = new CompanionVisualCatalog();
            var build = new LeagueBuildRecommendation();
            build.Rows.Add(new LeagueBuildAdvisorRow { IconReferences = new[] { "a|augment:0:b" } });
            Require(catalog.Update(22, null, build));
            Require(!catalog.Update(22, null, build));
            string reference;
            Require(catalog.TryGetReference("build:0:0", out reference) && reference == "a|augment:0:b");
            // The old delimiter-joined fingerprint could conflate these two
            // maps. Compare keys and values separately instead.
            var guide = new MayhemChampionResult
            {
                AugmentRows = new List<MayhemAugmentRow> { new MayhemAugmentRow { IconUrl = "b" } }
            };
            build.Rows[0].IconReferences = new[] { "a" };
            Require(catalog.Update(22, guide, build));
            Require(catalog.TryGetReference("augment:0", out reference) && reference == "b");
            var projected = catalog.AugmentRows;
            for (var i = 0; i < 1000; i++)
                Require(!catalog.Update(22, guide, build) && ReferenceEquals(projected, catalog.AugmentRows));
            build.Rows[0].IconReferences = new[] { "A" };
            Require(catalog.Update(22, guide, build));
            Require(catalog.Update(23, guide, build));
            Require(catalog.Update(23, null, build) && catalog.AugmentRows.Length == 0 &&
                !catalog.TryGetReference("augment:0", out reference));
            Require(catalog.Update(23, null, null) && !catalog.TryGetReference("build:0:0", out reference));
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Companion visual catalog contract failed.");
        }
    }
}
