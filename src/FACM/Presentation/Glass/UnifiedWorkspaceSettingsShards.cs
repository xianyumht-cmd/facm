using System;
using FACM.League;

namespace FACM.Presentation.Glass
{
    internal sealed class PostgameSettingsShard : IUnifiedWorkspaceShard
    {
        public string Id { get { return "league.postgame-settings"; } }
        public string Route { get { return "postgame-settings"; } }
        public bool Recognizes(string message)
        { return message != null && message.StartsWith("save-postgame:", StringComparison.Ordinal); }
        public void Open(UnifiedWorkspaceForm workspace, bool pushHistory)
        { workspace.OpenPostgameSettings(pushHistory); }
        public void Ready(UnifiedWorkspaceForm workspace) { workspace.SyncPostgameSettings(); }
        public void Handle(UnifiedWorkspaceForm workspace, string message)
        { workspace.ApplyPostgameSettings(message.Substring("save-postgame:".Length)); }
        public void CancelOutside(UnifiedWorkspaceForm workspace, string nextRoute) { }
    }

    internal sealed class AutoSelectionShard : IUnifiedWorkspaceShard
    {
        public string Id { get { return "league.auto-selection"; } }
        public string Route { get { return "auto-selection"; } }
        public bool Recognizes(string message)
        {
            return message != null && (
                message.StartsWith("save-selection:", StringComparison.Ordinal) ||
                message.StartsWith("selection-pause:", StringComparison.Ordinal) ||
                message == "selection-profiles-read" || message == "selection-profiles-cancel" ||
                message.StartsWith("selection-profiles-save:", StringComparison.Ordinal) ||
                message.StartsWith("selection-profiles-import:", StringComparison.Ordinal) ||
                message.StartsWith("selection-profiles-export:", StringComparison.Ordinal));
        }
        public void Open(UnifiedWorkspaceForm workspace, bool pushHistory)
        { workspace.OpenAutoSelection(pushHistory); }
        public void Ready(UnifiedWorkspaceForm workspace)
        {
            workspace.SyncAutoSelection();
            workspace.StartAutoSelectionCatalog();
        }
        public void Handle(UnifiedWorkspaceForm workspace, string message)
        {
            if (message.StartsWith("save-selection:", StringComparison.Ordinal))
                workspace.ApplyAutoSelection(message.Substring("save-selection:".Length));
            else if (message.StartsWith("selection-pause:", StringComparison.Ordinal))
                workspace.ApplySelectionPause(message.Substring("selection-pause:".Length));
            else if (message == "selection-profiles-read") workspace.ReadSelectionProfiles();
            else if (message == "selection-profiles-cancel") workspace.ClearSelectionProfileReview();
            else
            {
                var separator = message.IndexOf(':');
                workspace.EditSelectionProfiles(message.Substring("selection-profiles-".Length,
                    separator - "selection-profiles-".Length), message.Substring(separator + 1));
            }
        }
        public void CancelOutside(UnifiedWorkspaceForm workspace, string nextRoute)
        {
            if (nextRoute != Route)
            {
                workspace.CancelChampionCatalog();
                workspace.ClearSelectionProfileReview();
            }
        }
    }

    internal sealed class MatchmakingSettingsShard : IUnifiedWorkspaceShard
    {
        public string Id { get { return "league.matchmaking-settings"; } }
        public string Route { get { return "matchmaking-settings"; } }
        public bool Recognizes(string message)
        { return message != null && message.StartsWith("save-matchmaking:", StringComparison.Ordinal); }
        public void Open(UnifiedWorkspaceForm workspace, bool pushHistory)
        { workspace.OpenMatchmakingSettings(pushHistory); }
        public void Ready(UnifiedWorkspaceForm workspace) { workspace.SyncMatchmakingSettings(); }
        public void Handle(UnifiedWorkspaceForm workspace, string message)
        { workspace.ApplyMatchmakingSettings(message.Substring("save-matchmaking:".Length)); }
        public void CancelOutside(UnifiedWorkspaceForm workspace, string nextRoute) { }
    }

    internal sealed class EfficiencyShard : IUnifiedWorkspaceShard
    {
        public string Id { get { return "league.efficiency"; } }
        public string Route { get { return LeagueHubNavigation.Efficiency; } }
        public bool Recognizes(string message)
        {
            return message != null && (
                message.StartsWith("toggle:", StringComparison.Ordinal) ||
                message.StartsWith("automation-preset:", StringComparison.Ordinal) ||
                message.StartsWith("hotkeys-save:", StringComparison.Ordinal) ||
                message == "quick-action:close-lobby" ||
                message == "insight:open" || message == "insight:refresh" || message == "insight:close" ||
                message == "room:read" || RecognizesRoom(message) ||
                message == "repair-action:exit" ||
                message == "repair-action:restart" ||
                message == "repair-action:window");
        }
        private static bool RecognizesRoom(string message)
        {
            int revision;
            LeagueLobbyRoomAction action;
            long value;
            return message == "room:review:read" || UnifiedWorkspaceQuickToolsAdapter.TryParsePostgameReviewPage(message, out _, out _) ||
                UnifiedWorkspaceQuickToolsAdapter.TryParsePostgameReviewFilter(message, out _, out _) ||
                UnifiedWorkspaceConversationAdapter.Recognizes(message) ||
                UnifiedWorkspacePostgameSocialAdapter.Recognizes(message) ||
                UnifiedWorkspaceQuickToolsAdapter.RecognizesSocialCommand(message) ||
                UnifiedWorkspaceQuickToolsAdapter.RecognizesCustomRoomCommand(message) ||
                UnifiedWorkspaceQuickToolsAdapter.RecognizesLootCommand(message) ||
                UnifiedWorkspaceQuickToolsAdapter.TryParseRoomCommand(message, out revision, out action, out value);
        }
        public void Open(UnifiedWorkspaceForm workspace, bool pushHistory)
        { workspace.OpenQuickTools(pushHistory); }
        public void Ready(UnifiedWorkspaceForm workspace)
        {
            workspace.SyncQuickSettings();
            workspace.SyncRepairState();
        }
        public void Handle(UnifiedWorkspaceForm workspace, string message)
        {
            if (message.StartsWith("toggle:", StringComparison.Ordinal))
                workspace.ApplyQuickSetting(message.Substring("toggle:".Length));
            else if (message.StartsWith("automation-preset:", StringComparison.Ordinal))
                workspace.ApplyAutomationPreset(message.Substring("automation-preset:".Length));
            else if (message.StartsWith("hotkeys-save:", StringComparison.Ordinal))
                workspace.SaveQuickHotkeys(message.Substring("hotkeys-save:".Length));
            else if (message == "quick-action:close-lobby") workspace.CloseQuickLobby();
            else if (message == "insight:open") workspace.OpenQuickInsights();
            else if (message == "insight:refresh") workspace.RefreshQuickInsights();
            else if (message == "insight:close") workspace.CancelQuickInsights();
            else if (message == "room:read" || RecognizesRoom(message)) workspace.HandleQuickRoom(message);
            else workspace.ApplyRepairAction(message.Substring("repair-action:".Length));
        }
        public void CancelOutside(UnifiedWorkspaceForm workspace, string nextRoute)
        { if (!string.Equals(nextRoute, Route, StringComparison.Ordinal)) workspace.CancelQuickInsights(); }
    }

    internal sealed class AppearanceShard : IUnifiedWorkspaceShard
    {
        public string Id { get { return "ggman.appearance"; } }
        public string Route { get { return "appearance"; } }
        public bool Recognizes(string message)
        {
            return message == "pet-refresh" || message == "pet-disable" ||
                message == "pet-reset" ||
                (message != null && (message.StartsWith("pet-select:", StringComparison.Ordinal) ||
                                     message.StartsWith("theme:", StringComparison.Ordinal)));
        }
        public void Open(UnifiedWorkspaceForm workspace, bool pushHistory)
        { workspace.OpenAppearance(pushHistory); }
        public void Ready(UnifiedWorkspaceForm workspace)
        { workspace.SyncUnifiedPetOptions(); }
        public void Handle(UnifiedWorkspaceForm workspace, string message)
        {
            if (message == "pet-refresh") workspace.SyncUnifiedPetOptions();
            else if (message.StartsWith("pet-select:", StringComparison.Ordinal))
                workspace.ApplyUnifiedPetChoice(message.Substring("pet-select:".Length));
            else if (message == "pet-disable" || message == "pet-reset")
                workspace.ApplyUnifiedPetAction(message.Substring("pet-".Length));
            else if (message.StartsWith("theme:", StringComparison.Ordinal))
                workspace.ApplyTheme(message.Substring("theme:".Length));
        }
        public void CancelOutside(UnifiedWorkspaceForm workspace, string nextRoute) { }
    }
}
