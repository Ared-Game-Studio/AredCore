using System.Collections.Generic;
using System.Text;

namespace Ared.Core.LocalNotification.Editor
{
    /// <summary>
    /// Shapes Persian/Arabic text into connected Unicode Presentation Forms and applies
    /// grapheme-safe BiDi visual reordering for previewing RTL text inside Unity Editor.
    /// The underlying serialized string must remain in logical Unicode order for Android/iOS.
    /// </summary>
    internal static class RtlTextShaper
    {
        private readonly struct GlyphForms
        {
            public readonly char Isolated;
            public readonly char Final;
            public readonly char Initial;
            public readonly char Medial;
            public bool JoinsFollowing => Initial != '\0';

            public GlyphForms(char isolated, char final, char initial = '\0', char medial = '\0')
            {
                Isolated = isolated;
                Final = final;
                Initial = initial;
                Medial = medial;
            }
        }

        private enum CharDirection
        {
            Neutral,
            Ltr,
            Rtl
        }

        private const char Zwnj = '\u200C';
        private const char Zwj = '\u200D';
        private const char Lam = '\u0644';
        private const char Tatweel = '\u0640';

        private static readonly Dictionary<char, GlyphForms> LetterForms = new Dictionary<char, GlyphForms>
        {
            // Non-joining
            ['\u0621'] = new GlyphForms('\uFE80', '\uFE80'), // ء

            // Right-joining only
            ['\u0622'] = new GlyphForms('\uFE81', '\uFE82'), // آ
            ['\u0623'] = new GlyphForms('\uFE83', '\uFE84'), // أ
            ['\u0624'] = new GlyphForms('\uFE85', '\uFE86'), // ؤ
            ['\u0625'] = new GlyphForms('\uFE87', '\uFE88'), // إ
            ['\u0627'] = new GlyphForms('\uFE8D', '\uFE8E'), // ا
            ['\u0629'] = new GlyphForms('\uFE93', '\uFE94'), // ة
            ['\u062F'] = new GlyphForms('\uFEA9', '\uFEAA'), // د
            ['\u0630'] = new GlyphForms('\uFEAB', '\uFEAC'), // ذ
            ['\u0631'] = new GlyphForms('\uFEAD', '\uFEAE'), // ر
            ['\u0632'] = new GlyphForms('\uFEAF', '\uFEB0'), // ز
            ['\u0698'] = new GlyphForms('\uFB8A', '\uFB8B'), // ژ (Persian)
            ['\u0648'] = new GlyphForms('\uFEED', '\uFEEE'), // و
            ['\u0649'] = new GlyphForms('\uFEEF', '\uFEF0'), // ى
            ['\u06C0'] = new GlyphForms('\uFBA4', '\uFBA5'), // ۀ (Persian heh with yeh above)

            // Dual-joining (Arabic & Persian)
            ['\u0626'] = new GlyphForms('\uFE89', '\uFE8A', '\uFE8B', '\uFE8C'), // ئ
            ['\u0628'] = new GlyphForms('\uFE8F', '\uFE90', '\uFE91', '\uFE92'), // ب
            ['\u067E'] = new GlyphForms('\uFB56', '\uFB57', '\uFB58', '\uFB59'), // پ (Persian)
            ['\u062A'] = new GlyphForms('\uFE95', '\uFE96', '\uFE97', '\uFE98'), // ت
            ['\u062B'] = new GlyphForms('\uFE99', '\uFE9A', '\uFE9B', '\uFE9C'), // ث
            ['\u062C'] = new GlyphForms('\uFE9D', '\uFE9E', '\uFE9F', '\uFEA0'), // ج
            ['\u0686'] = new GlyphForms('\uFB7A', '\uFB7B', '\uFB7C', '\uFB7D'), // چ (Persian)
            ['\u062D'] = new GlyphForms('\uFEA1', '\uFEA2', '\uFEA3', '\uFEA4'), // ح
            ['\u062E'] = new GlyphForms('\uFEA5', '\uFEA6', '\uFEA7', '\uFEA8'), // خ
            ['\u0633'] = new GlyphForms('\uFEB1', '\uFEB2', '\uFEB3', '\uFEB4'), // س
            ['\u0634'] = new GlyphForms('\uFEB5', '\uFEB6', '\uFEB7', '\uFEB8'), // ش
            ['\u0635'] = new GlyphForms('\uFEB9', '\uFEBA', '\uFEBB', '\uFEBC'), // ص
            ['\u0636'] = new GlyphForms('\uFEBD', '\uFEBE', '\uFEBF', '\uFEC0'), // ض
            ['\u0637'] = new GlyphForms('\uFEC1', '\uFEC2', '\uFEC3', '\uFEC4'), // ط
            ['\u0638'] = new GlyphForms('\uFEC5', '\uFEC6', '\uFEC7', '\uFEC8'), // ظ
            ['\u0639'] = new GlyphForms('\uFEC9', '\uFECA', '\uFECB', '\uFECC'), // ع
            ['\u063A'] = new GlyphForms('\uFECD', '\uFECE', '\uFECF', '\uFED0'), // غ
            ['\u0641'] = new GlyphForms('\uFED1', '\uFED2', '\uFED3', '\uFED4'), // ف
            ['\u0642'] = new GlyphForms('\uFED5', '\uFED6', '\uFED7', '\uFED8'), // ق
            ['\u0643'] = new GlyphForms('\uFED9', '\uFEDA', '\uFEDB', '\uFEDC'), // ك (Arabic)
            ['\u06A9'] = new GlyphForms('\uFB8E', '\uFB8F', '\uFB90', '\uFB91'), // ک (Persian)
            ['\u06AF'] = new GlyphForms('\uFB92', '\uFB93', '\uFB94', '\uFB95'), // گ (Persian)
            ['\u0644'] = new GlyphForms('\uFEDD', '\uFEDE', '\uFEDF', '\uFEE0'), // ل
            ['\u0645'] = new GlyphForms('\uFEE1', '\uFEE2', '\uFEE3', '\uFEE4'), // م
            ['\u0646'] = new GlyphForms('\uFEE5', '\uFEE6', '\uFEE7', '\uFEE8'), // ن
            ['\u0647'] = new GlyphForms('\uFEE9', '\uFEEA', '\uFEEB', '\uFEEC'), // ه
            ['\u064A'] = new GlyphForms('\uFEF1', '\uFEF2', '\uFEF3', '\uFEF4'), // ي (Arabic)
            ['\u06CC'] = new GlyphForms('\uFBFC', '\uFBFD', '\uFBFE', '\uFBFF'), // ی (Persian)
            [Tatweel] = new GlyphForms(Tatweel, Tatweel, Tatweel, Tatweel),      // ـ (Kashida)
        };

        private static readonly Dictionary<char, (char isolated, char final)> LamAlefLigatures =
            new Dictionary<char, (char, char)>
            {
                ['\u0622'] = ('\uFEF5', '\uFEF6'), // لآ
                ['\u0623'] = ('\uFEF7', '\uFEF8'), // لأ
                ['\u0625'] = ('\uFEF9', '\uFEFA'), // لإ
                ['\u0627'] = ('\uFEFB', '\uFEFC'), // لا
            };

        /// <summary>
        /// Shapes and reorders a logical RTL string for visual display in Unity's LTR renderer.
        /// Preserves newlines, LTR runs (English/numbers), and multi-codepoint emojis intact.
        /// </summary>
        public static string ShapeForVisualPreview(string logicalText)
        {
            if (string.IsNullOrEmpty(logicalText))
                return string.Empty;

            var normalized = logicalText.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = normalized.Split('\n');
            var result = new StringBuilder(logicalText.Length);

            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) result.Append('\n');
                result.Append(ShapeAndReorderLine(lines[i]));
            }

            return result.ToString();
        }

        private static string ShapeAndReorderLine(string line)
        {
            if (string.IsNullOrEmpty(line))
                return string.Empty;

            string shaped = ShapeArabicPersian(line);
            return ReorderRtlLine(shaped);
        }

        internal static string ShapeArabicPersian(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            var sb = new StringBuilder(input.Length);
            int len = input.Length;

            for (int i = 0; i < len; i++)
            {
                char c = input[i];

                // ZWNJ breaks joining between adjacent letters; omit in visual preview to avoid missing-glyph boxes
                if (c == Zwnj)
                    continue;

                if (IsDiacritic(c))
                {
                    sb.Append(c);
                    continue;
                }

                // Handle Lam + Alef ligatures (ignoring intervening diacritics)
                if (c == Lam)
                {
                    int nextIdx = FindNextNonDiacritic(input, i + 1);
                    if (nextIdx >= 0 && LamAlefLigatures.TryGetValue(input[nextIdx], out var ligature))
                    {
                        bool prevJoins = CanPreviousJoin(input, i);
                        sb.Append(prevJoins ? ligature.final : ligature.isolated);
                        // Preserve any diacritics that appeared between Lam and Alef
                        for (int d = i + 1; d < nextIdx; d++)
                            sb.Append(input[d]);
                        i = nextIdx;
                        continue;
                    }
                }

                if (!LetterForms.TryGetValue(c, out var forms))
                {
                    sb.Append(c);
                    continue;
                }

                bool joinPrev = CanPreviousJoin(input, i) && forms.Final != forms.Isolated;
                bool joinNext = forms.JoinsFollowing && CanNextJoin(input, i);

                if (joinPrev && joinNext)
                    sb.Append(forms.Medial);
                else if (joinPrev)
                    sb.Append(forms.Final);
                else if (joinNext)
                    sb.Append(forms.Initial);
                else
                    sb.Append(forms.Isolated);
            }

            return sb.ToString();
        }

        private static int FindPreviousNonDiacritic(string s, int startIdx)
        {
            for (int i = startIdx; i >= 0; i--)
            {
                if (!IsDiacritic(s[i]))
                    return i;
            }
            return -1;
        }

        private static int FindNextNonDiacritic(string s, int startIdx)
        {
            for (int i = startIdx; i < s.Length; i++)
            {
                if (!IsDiacritic(s[i]))
                    return i;
            }
            return -1;
        }

        private static bool CanPreviousJoin(string s, int index)
        {
            int prevIdx = FindPreviousNonDiacritic(s, index - 1);
            if (prevIdx < 0) return false;

            char prev = s[prevIdx];
            if (prev == Zwnj) return false;

            return LetterForms.TryGetValue(prev, out var prevForms) && prevForms.JoinsFollowing;
        }

        private static bool CanNextJoin(string s, int index)
        {
            int nextIdx = FindNextNonDiacritic(s, index + 1);
            if (nextIdx < 0) return false;

            char next = s[nextIdx];
            if (next == Zwnj) return false;

            // Hamza (0x0621) does not join to the previous letter
            if (next == '\u0621') return false;

            return LetterForms.ContainsKey(next);
        }

        private static bool IsDiacritic(char c)
        {
            return (c >= '\u064B' && c <= '\u065F') || c == '\u0670';
        }

        private static string ReorderRtlLine(string shaped)
        {
            var clusters = SplitGraphemeClusters(shaped);
            if (clusters.Count <= 1)
                return shaped;

            // Classify each grapheme cluster
            var dirs = new CharDirection[clusters.Count];
            for (int i = 0; i < clusters.Count; i++)
            {
                dirs[i] = ClassifyCluster(clusters[i]);
            }

            // Build visual tokens: LTR runs stay left-to-right as single tokens; RTL & neutral clusters are individual tokens
            var tokens = new List<string>(clusters.Count);
            int idx = 0;
            while (idx < clusters.Count)
            {
                if (dirs[idx] == CharDirection.Ltr)
                {
                    int start = idx;
                    int lastLtr = idx;
                    idx++;
                    while (idx < clusters.Count)
                    {
                        if (dirs[idx] == CharDirection.Ltr)
                        {
                            lastLtr = idx;
                            idx++;
                        }
                        else if (dirs[idx] == CharDirection.Neutral && IsLtrInternalConnector(clusters[idx]))
                        {
                            // Peek ahead: keep neutral connector inside LTR run only if followed by another LTR cluster
                            int peek = idx + 1;
                            while (peek < clusters.Count && dirs[peek] == CharDirection.Neutral && IsLtrInternalConnector(clusters[peek]))
                                peek++;

                            if (peek < clusters.Count && dirs[peek] == CharDirection.Ltr)
                            {
                                idx++;
                            }
                            else
                            {
                                break;
                            }
                        }
                        else
                        {
                            break;
                        }
                    }

                    var runSb = new StringBuilder();
                    for (int k = start; k <= lastLtr; k++)
                        runSb.Append(clusters[k]);
                    tokens.Add(runSb.ToString());
                    idx = lastLtr + 1;
                }
                else
                {
                    tokens.Add(MirrorIfBracket(clusters[idx]));
                    idx++;
                }
            }

            tokens.Reverse();

            var output = new StringBuilder(shaped.Length);
            for (int i = 0; i < tokens.Count; i++)
                output.Append(tokens[i]);

            return output.ToString();
        }

        /// <summary>
        /// Splits a string into atomic grapheme clusters so surrogate-pair emojis, ZWJ sequences,
        /// skin-tone modifiers, variation selectors, and combining diacritics are never split apart.
        /// </summary>
        private static List<string> SplitGraphemeClusters(string s)
        {
            var clusters = new List<string>(s.Length);
            int i = 0;
            int len = s.Length;

            while (i < len)
            {
                int start = i;
                i += NextCodePointLength(s, i);

                // Attach trailing combining marks, variation selectors, skin-tone modifiers, and ZWJ sequences
                while (i < len)
                {
                    int cp = char.ConvertToUtf32(s, i);
                    int cpLen = NextCodePointLength(s, i);

                    if (cp == Zwj)
                    {
                        i += cpLen;
                        if (i < len)
                            i += NextCodePointLength(s, i);
                        continue;
                    }

                    if (IsTrailingClusterCodePoint(cp))
                    {
                        i += cpLen;
                        continue;
                    }

                    // Regional indicator flag pairs (e.g. 🇮🇷)
                    int firstCp = char.ConvertToUtf32(s, start);
                    if (IsRegionalIndicator(firstCp) && IsRegionalIndicator(cp) && (i - start) == 2)
                    {
                        i += cpLen;
                        continue;
                    }

                    break;
                }

                clusters.Add(s.Substring(start, i - start));
            }

            return clusters;
        }

        private static int NextCodePointLength(string s, int index)
        {
            if (index + 1 < s.Length && char.IsHighSurrogate(s[index]) && char.IsLowSurrogate(s[index + 1]))
                return 2;
            return 1;
        }

        private static bool IsTrailingClusterCodePoint(int cp)
        {
            return (cp >= 0x064B && cp <= 0x065F) ||  // Arabic diacritics
                   cp == 0x0670 ||                     // Superscript alef
                   (cp >= 0x0300 && cp <= 0x036F) ||   // Combining diacritical marks
                   cp == 0xFE0E || cp == 0xFE0F ||     // Variation selectors
                   cp == 0x20E3 ||                     // Combining enclosing keycap
                   (cp >= 0x1F3FB && cp <= 0x1F3FF);   // Emoji skin tone modifiers
        }

        private static bool IsRegionalIndicator(int cp)
        {
            return cp >= 0x1F1E6 && cp <= 0x1F1FF;
        }

        private static CharDirection ClassifyCluster(string cluster)
        {
            if (string.IsNullOrEmpty(cluster))
                return CharDirection.Neutral;

            char c = cluster[0];

            // Surrogate pair (emojis, etc.) -> Neutral so it moves cleanly in RTL order without reversing
            if (char.IsSurrogate(c))
                return CharDirection.Neutral;

            // Digits (ASCII, Arabic-Indic, Extended Arabic-Indic / Persian) are always rendered LTR
            if ((c >= '0' && c <= '9') ||
                (c >= '\u0660' && c <= '\u0669') ||
                (c >= '\u06F0' && c <= '\u06F9'))
                return CharDirection.Ltr;

            // Latin letters
            if ((c >= 'A' && c <= 'Z') ||
                (c >= 'a' && c <= 'z') ||
                (c >= '\u00C0' && c <= '\u024F'))
                return CharDirection.Ltr;

            // Arabic / Persian / Hebrew / Presentation Forms
            if ((c >= '\u0590' && c <= '\u06FF') ||
                (c >= '\u0750' && c <= '\u077F') ||
                (c >= '\u08A0' && c <= '\u08FF') ||
                (c >= '\uFB50' && c <= '\uFDFF') ||
                (c >= '\uFE70' && c <= '\uFEFF'))
                return CharDirection.Rtl;

            return CharDirection.Neutral;
        }

        private static bool IsLtrInternalConnector(string cluster)
        {
            if (cluster.Length != 1) return false;
            char c = cluster[0];
            return c == ' ' || c == ':' || c == '.' || c == ',' || c == '-' || c == '/' || c == '+' || c == '%' || c == '_';
        }

        private static string MirrorIfBracket(string cluster)
        {
            if (cluster.Length != 1) return cluster;
            return cluster[0] switch
            {
                '(' => ")",
                ')' => "(",
                '[' => "]",
                ']' => "[",
                '{' => "}",
                '}' => "{",
                '<' => ">",
                '>' => "<",
                '«' => "»",
                '»' => "«",
                _ => cluster
            };
        }
    }
}
