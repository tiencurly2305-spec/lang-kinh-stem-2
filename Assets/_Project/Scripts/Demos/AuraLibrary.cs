using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CardboardXR.Demos
{
    /// <summary>Immutable, local-only answers. Build once, outside the render loop.</summary>
    public sealed class AuraLibrary
    {
        readonly Dictionary<string, string>[] index = new Dictionary<string, string>[16];

        static AuraCards.Card Card(int id) => id < 4 ? AuraCards.Physics[id] :
            id < 10 ? AuraCards.Biology[id-4] : AuraCards.Chemistry[id-10];

        static string Key(string question)
        {
            string value = AuraVoice.Utterance(question);
            if (value.EndsWith("?", StringComparison.Ordinal) || value.EndsWith(".", StringComparison.Ordinal))
                value = value.Substring(0, value.Length-1).TrimEnd();
            return value;
        }

        public AuraLibrary()
        {
            for (int id = 0; id < index.Length; ++id)
            {
                var card = Card(id);
                index[id] = new Dictionary<string, string>(StringComparer.Ordinal) {
                    { Key(card.Question), card.Answer }, { "xem lời giải", card.Answer },
                    { "giải thích", card.Answer }, { "đọc câu hỏi", card.Question }
                };
            }
            // Reference A01/A06. The existing Fe + HCl card is Unity lesson 10.
            index[10].Add("giải thích vi mô", Card(10).Answer);
        }

        // The host selects a reviewed local text asset. No auto-loading of the draft.
        public static AuraLibrary WithSupplement(string rows)
        {
            if (string.IsNullOrWhiteSpace(rows) || rows.Length > 512000)
                throw new FormatException("Missing or oversized AURA supplement");
            var result = new AuraLibrary();
            using var input = new StringReader(rows);
            int number = 0;
            string row;
            while ((row = input.ReadLine()) != null)
            {
                ++number;
                var parts = row.Split('|');
                if (parts.Length != 3 || !int.TryParse(parts[0], NumberStyles.None,
                    CultureInfo.InvariantCulture, out int id) || id < 0 || id >= result.index.Length)
                    throw new FormatException("Invalid AURA row " + number);
                string key = Key(parts[1]);
                string text = parts[2].Trim();
                if (key.Length == 0 || AuraVoice.Command(key) != null || result.index[id].ContainsKey(key) ||
                    text.Length == 0 || text.Length > 500 || text.Contains("<") || text.Contains(">"))
                    throw new FormatException("Ambiguous or invalid AURA row " + number);
                result.index[id].Add(key, text);
            }
            return result;
        }

        public bool TryAnswer(int id, string question, out string message)
        {
            message = null;
            return id >= 0 && id < index.Length && index[id].TryGetValue(Key(question), out message);
        }
    }
}
