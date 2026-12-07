namespace FACM.League
{
    internal static class LeagueSearchText
    {
        // Normalize ASCII-width variants for search only; never alter stored text or identifiers.
        internal static string FoldWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            char[] folded = null;
            for (var index = 0; index < text.Length; index++)
            {
                var value = text[index];
                if (value == '\u3000' || value >= '\uff01' && value <= '\uff5e')
                {
                    if (folded == null) folded = text.ToCharArray();
                    folded[index] = value == '\u3000' ? ' ' : (char)(value - 0xfee0);
                }
            }
            return folded == null ? text : new string(folded);
        }
    }
}
