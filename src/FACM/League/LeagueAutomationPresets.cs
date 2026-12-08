using System;
using System.Collections.Generic;
using System.Linq;
using FACM.Services;

namespace FACM.League
{
    [Flags]
    internal enum LeagueAutomation
    {
        Accept = 1, Reminder = 2, Return = 4, Reconnect = 8, Honor = 16,
        Minimize = 32, Tray = 64, Recommend = 128, Loadout = 256, Pick = 512,
        Ban = 1024, Invitations = 2048, Leader = 4096, Search = 8192
    }

    internal static class LeagueAutomationPresets
    {
        private sealed class Setting
        {
            internal LeagueAutomation Bit;
            internal string Name;
            internal Func<AppSettings, bool> Get;
            internal Action<AppSettings, bool> Set;
        }

        private static Setting Entry(LeagueAutomation bit, string name,
            Func<AppSettings, bool> get, Action<AppSettings, bool> set)
        { return new Setting { Bit = bit, Name = name, Get = get, Set = set }; }

        private static readonly Setting[] Settings =
        {
            Entry(LeagueAutomation.Accept, "自动接受", s => s.LeagueAutoAcceptEnabled, (s,v) => s.LeagueAutoAcceptEnabled = v),
            Entry(LeagueAutomation.Reminder, "对局确认提醒", s => s.LeagueReadyReminderEnabled, (s,v) => s.LeagueReadyReminderEnabled = v),
            Entry(LeagueAutomation.Return, "自动返回大厅", s => s.LeagueAutoReturnLobbyEnabled, (s,v) => s.LeagueAutoReturnLobbyEnabled = v),
            Entry(LeagueAutomation.Reconnect, "自动重连", s => s.LeagueAutoReconnectEnabled, (s,v) => s.LeagueAutoReconnectEnabled = v),
            Entry(LeagueAutomation.Honor, "自动点赞", s => s.LeagueAutoHonorTeammateEnabled, (s,v) => s.LeagueAutoHonorTeammateEnabled = v),
            Entry(LeagueAutomation.Minimize, "排队最小化", s => s.LeagueQueueMinimizeEnabled, (s,v) => s.LeagueQueueMinimizeEnabled = v),
            Entry(LeagueAutomation.Tray, "排队托盘通知", s => s.LeagueQueueTrayEnabled, (s,v) => s.LeagueQueueTrayEnabled = v),
            Entry(LeagueAutomation.Recommend, "自动应用推荐", s => s.LeagueAutoApplyRecommended, (s,v) => s.LeagueAutoApplyRecommended = v),
            Entry(LeagueAutomation.Loadout, "英雄符文与技能预设", s => s.LeagueChampionSpellPresetsEnabled, (s,v) => s.LeagueChampionSpellPresetsEnabled = v),
            Entry(LeagueAutomation.Pick, "自动选人", s => s.LeagueAutoPickEnabled, (s,v) => s.LeagueAutoPickEnabled = v),
            Entry(LeagueAutomation.Ban, "自动禁用", s => s.LeagueAutoBanEnabled, (s,v) => s.LeagueAutoBanEnabled = v),
            Entry(LeagueAutomation.Invitations, "自动处理邀请", s => s.LeagueAutoHandleInvitationsEnabled, (s,v) => s.LeagueAutoHandleInvitationsEnabled = v),
            Entry(LeagueAutomation.Leader, "自动移交队长", s => s.LeagueAutoSkipLeaderEnabled, (s,v) => s.LeagueAutoSkipLeaderEnabled = v),
            Entry(LeagueAutomation.Search, "自动开始匹配", s => s.LeagueAutoMatchmakingEnabled, (s,v) => s.LeagueAutoMatchmakingEnabled = v)
        };

        internal const int All = 16383;
        internal static readonly string[] Keys = { "basic", "semi", "full", "off", "undo" };
        internal static string Confirmation => UiTextRuntime.Text(UiTextKeys.AutomationPresetConfirm);
        private const LeagueAutomation Basic = LeagueAutomation.Accept | LeagueAutomation.Reminder |
            LeagueAutomation.Return | LeagueAutomation.Reconnect;
        private const LeagueAutomation Semi = Basic | LeagueAutomation.Honor | LeagueAutomation.Minimize |
            LeagueAutomation.Tray | LeagueAutomation.Recommend | LeagueAutomation.Loadout;
        private const LeagueAutomation Consequential = LeagueAutomation.Pick | LeagueAutomation.Ban |
            LeagueAutomation.Invitations | LeagueAutomation.Leader | LeagueAutomation.Search;

        internal static LeagueAutomation Read(AppSettings settings)
        {
            LeagueAutomation result = 0;
            foreach (var entry in Settings)
                if (entry.Get(settings)) result |= entry.Bit;
            return result;
        }

        private static void Write(AppSettings settings, LeagueAutomation value)
        {
            foreach (var entry in Settings) entry.Set(settings, (value & entry.Bit) != 0);
        }

        internal sealed class Preview
        {
            internal string Key, Name;
            internal LeagueAutomation Mask, Previous, Missing, Alternative;
            internal bool NeedsConfirmation => ((Mask & ~Previous) & Consequential) != 0;
            internal bool Changed => Mask != Previous;
            internal string[] Enabled => Names(Mask);
            internal string[] Disabled => Names((LeagueAutomation)All & ~(Mask | Missing | Alternative));
            internal string[] Unconfigured => Names(Missing);
            internal string[] Exclusive => Names(Alternative);
        }

        internal static Preview Resolve(AppSettings settings, string key)
        {
            LeagueAutomation requested;
            string name;
            switch (key)
            {
                case "basic": requested = Basic; name = UiTextRuntime.Text(UiTextKeys.AutomationPresetBasic); break;
                case "semi": requested = Semi; name = UiTextRuntime.Text(UiTextKeys.AutomationPresetSemi); break;
                case "full": requested = Semi | Consequential; name = UiTextRuntime.Text(UiTextKeys.AutomationPresetFull); break;
                case "off": requested = 0; name = UiTextRuntime.Text(UiTextKeys.AutomationPresetOff); break;
                case "undo":
                    if (!settings.LeagueAutomationUndoMask.HasValue) return null;
                    return new Preview { Key = key, Name = UiTextRuntime.Text(UiTextKeys.AutomationPresetUndo),
                        Mask = (LeagueAutomation)settings.LeagueAutomationUndoMask.Value, Previous = Read(settings) };
                default: return null;
            }
            LeagueAutomation missing = 0, alternative = 0;
            if ((requested & LeagueAutomation.Loadout) != 0)
            {
                // The existing recommendation/preset controller has one exclusive loadout owner.
                if (LeagueChampionRunePresets.Parse(settings.LeagueChampionRunePresets).Count > 0 ||
                    LeagueChampionSpellPresets.Parse(settings.LeagueChampionSpellPresets).Count > 0)
                    alternative = LeagueAutomation.Recommend;
                else missing |= LeagueAutomation.Loadout;
            }
            if ((requested & LeagueAutomation.Pick) != 0)
            {
                var profiles = LeagueAutoSelectProfiles.Parse(settings.LeagueAutoSelectProfiles);
                if (settings.LeagueAutoPickChampionId <= 0 && !profiles.Any(p => p.PickEnabled && p.Picks.Count > 0))
                    missing |= LeagueAutomation.Pick;
                if (settings.LeagueAutoBanChampionId <= 0 && !profiles.Any(p => p.BanEnabled && p.Bans.Count > 0))
                    missing |= LeagueAutomation.Ban;
                if (!LeagueInvitationPolicies.Parse(settings.LeagueInvitationStrategies).Values.Any(v => v != LeagueInvitationPolicies.Ignore))
                    missing |= LeagueAutomation.Invitations;
            }
            return new Preview { Key = key, Name = name, Previous = Read(settings),
                Mask = requested & ~(missing | alternative), Missing = missing, Alternative = alternative };
        }

        internal static string Current(AppSettings settings)
        {
            foreach (var key in new[] { "off", "basic", "semi", "full" })
            {
                var preview = Resolve(settings, key);
                if (!preview.Changed) return preview.Name;
            }
            return UiTextRuntime.Text(UiTextKeys.AutomationPresetCustom);
        }

        private static string[] Names(LeagueAutomation mask) =>
            Settings.Where(entry => (mask & entry.Bit) != 0).Select(entry => entry.Name).ToArray();

        internal static string Describe(Preview preview)
        {
            if (preview == null) return string.Empty;
            var lines = new List<string>();
            if (preview.Enabled.Length != 0) lines.Add(UiTextRuntime.Text(UiTextKeys.AutomationPresetEnable) + "　" + string.Join("、", preview.Enabled));
            if (preview.Disabled.Length != 0) lines.Add(UiTextRuntime.Text(UiTextKeys.AutomationPresetDisable) + "　" + string.Join("、", preview.Disabled));
            if (preview.Unconfigured.Length != 0) lines.Add(UiTextRuntime.Text(UiTextKeys.AutomationPresetNeedsSetup) + "　" + string.Join("、", preview.Unconfigured));
            if (preview.Exclusive.Length != 0) lines.Add(UiTextRuntime.Text(UiTextKeys.AutomationPresetExclusive) + "　" + string.Join("、", preview.Exclusive));
            return string.Join(Environment.NewLine, lines);
        }

        internal static bool Apply(AppSettings settings, Preview preview, Func<bool> save)
        {
            if (preview == null || !preview.Changed || preview.Previous != Read(settings)) return false;
            var oldUndo = settings.LeagueAutomationUndoMask;
            var deferred = settings.AutomationDeferred;
            settings.AutomationDeferred = (deferred | (preview.Mask & ~preview.Previous)) & preview.Mask;
            Write(settings, preview.Mask);
            settings.LeagueAutomationUndoMask = preview.Key == "undo" ? (int?)null : (int)preview.Previous;
            if (save()) return true;
            Write(settings, preview.Previous);
            settings.LeagueAutomationUndoMask = oldUndo;
            settings.AutomationDeferred = deferred;
            return false;
        }

        internal static void ValidateForSmokeTest()
        {
            var settings = new AppSettings { LeagueAutoPickChampionId = 42, LeagueAutoAcceptDelayMs = 3123 };
            var basic = Resolve(settings, "basic");
            if (basic.Mask != Basic || !Apply(settings, basic, () => true) ||
                settings.AutomationDeferred != Basic || Current(settings) != basic.Name) throw new InvalidOperationException("Preset basic.");
            var semi = Resolve(settings, "semi");
            if (semi.Mask != (Semi & ~LeagueAutomation.Loadout) ||
                !Apply(settings, semi, () => true) || Current(settings) != semi.Name) throw new InvalidOperationException("Preset semi.");
            var full = Resolve(settings, "full");
            if (!full.NeedsConfirmation || (full.Mask & LeagueAutomation.Pick) == 0 ||
                (full.Mask & (LeagueAutomation.Ban | LeagueAutomation.Invitations | LeagueAutomation.Loadout)) != 0 ||
                Apply(settings, full, () => false) || Read(settings) != semi.Mask)
                throw new InvalidOperationException("Preset full rollback.");
            if (!Apply(settings, full, () => true) || Current(settings) != full.Name || settings.LeagueAutoPickChampionId != 42 ||
                settings.LeagueAutoAcceptDelayMs != 3123) throw new InvalidOperationException("Preset full.");
            var restored = AppSettings.ParseLines(settings.BuildLines());
            if (Read(restored) != full.Mask || restored.LeagueAutomationUndoMask != (int)semi.Mask ||
                restored.LeagueAutoAcceptDelayMs != 3123 || restored.AutomationDeferred != 0)
                throw new InvalidOperationException("Preset settings round-trip.");
            settings.LeagueAutoHonorTeammateEnabled = false;
            if (Current(settings) != UiTextRuntime.Text(UiTextKeys.AutomationPresetCustom) || !Apply(settings, Resolve(settings, "off"), () => true) ||
                Read(settings) != 0 || settings.AutomationDeferred != 0 ||
                !Apply(settings, Resolve(settings, "undo"), () => true) || settings.LeagueAutoHonorTeammateEnabled ||
                settings.LeagueAutomationUndoMask.HasValue) throw new InvalidOperationException("Preset undo.");
        }
    }
}
