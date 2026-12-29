using System;

namespace FACM.League
{
    internal sealed class LeagueQuickMessagePanelKey
    {
        private readonly string _name;
        private LeagueQuickMessagePanelKey(uint vk, string name)
        {
            Vk = vk;
            _name = name;
        }

        internal uint Vk { get; }
        internal bool Enabled { get { return Vk != 0; } }
        internal bool IsModifier { get { return Enabled && Vk != 0xC0; } }
        public override string ToString() { return _name; }

        internal static string Normalize(string text)
        {
            LeagueQuickMessagePanelKey binding;
            string error;
            return TryParse(text, out binding, out error) ? binding.ToString() : string.Empty;
        }

        internal static bool TryParse(string text, out LeagueQuickMessagePanelKey binding, out string error)
        {
            error = string.Empty;
            switch ((text ?? "").Trim().ToUpperInvariant())
            {
                case "": binding = new LeagueQuickMessagePanelKey(0, ""); break;
                case "CTRL": binding = new LeagueQuickMessagePanelKey(0x11, "Ctrl"); break;
                case "ALT": binding = new LeagueQuickMessagePanelKey(0x12, "Alt"); break;
                case "SHIFT": binding = new LeagueQuickMessagePanelKey(0x10, "Shift"); break;
                case "OEMTILDE":
                case "~": binding = new LeagueQuickMessagePanelKey(0xC0, "~"); break;
                default:
                    binding = null;
                    error = LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.QuickMessagePanelInvalid);
                    return false;
            }
            return true;
        }
    }
}
