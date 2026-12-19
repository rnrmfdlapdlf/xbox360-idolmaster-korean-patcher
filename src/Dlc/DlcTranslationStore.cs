using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ImasKoreanPatcher
{
    // 아이도라 번역 JSONL(catalog, text_id, ko_text)을 카탈로그별 text_id → 한국어 표로 읽는다.
    internal static class DlcTranslationStore
    {
        public static Dictionary<int, Dictionary<string, string>> Load(string path, HangulRemapper remapper)
        {
            if (!File.Exists(path))
            {
                throw new GameDataException("아이도라 번역 파일이 없습니다: " + path);
            }

            Dictionary<int, Dictionary<string, string>> result = new Dictionary<int, Dictionary<string, string>>();
            List<string> koreanTexts = new List<string>();
            int lineNumber = 0;
            foreach (string line in File.ReadLines(path, Encoding.UTF8))
            {
                lineNumber++;
                if (String.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                int catalog = ReadCatalog(line, lineNumber);
                string textId = JsonTranslationStore.TryReadStringProperty(line, "text_id");
                string korean = JsonTranslationStore.TryReadStringProperty(line, "ko_text");
                if (String.IsNullOrEmpty(textId) || korean == null)
                {
                    throw new GameDataException("아이도라 번역 " + lineNumber + "행에 text_id 또는 ko_text가 없습니다.");
                }

                // 이름표 자리의 전각 공백처럼 비어 보이는 행은 원문을 그대로 둔다.
                if (String.IsNullOrWhiteSpace(korean))
                {
                    continue;
                }

                Dictionary<string, string> catalogRows;
                if (!result.TryGetValue(catalog, out catalogRows))
                {
                    catalogRows = new Dictionary<string, string>(StringComparer.Ordinal);
                    result.Add(catalog, catalogRows);
                }

                string existing;
                if (catalogRows.TryGetValue(textId, out existing) && !String.Equals(existing, korean, StringComparison.Ordinal))
                {
                    throw new GameDataException("아이도라 번역 " + lineNumber + "행: 같은 text_id에 다른 번역이 있습니다(" + textId + ").");
                }

                catalogRows[textId] = korean;
                koreanTexts.Add(korean);
            }

            // 본편 리맵에 없는 한글이 있으면 여기서 멈춘다. 그대로 넣으면 게임에서 글자가 비어 보인다.
            remapper.ValidateAll(koreanTexts);
            return result;
        }

        private static int ReadCatalog(string line, int lineNumber)
        {
            const string Needle = "\"catalog\"";
            int nameIndex = line.IndexOf(Needle, StringComparison.Ordinal);
            int colonIndex = nameIndex < 0 ? -1 : line.IndexOf(':', nameIndex + Needle.Length);
            if (colonIndex >= 0)
            {
                int start = colonIndex + 1;
                while (start < line.Length && Char.IsWhiteSpace(line[start]))
                {
                    start++;
                }

                int end = start;
                while (end < line.Length && Char.IsDigit(line[end]))
                {
                    end++;
                }

                int catalog;
                if (end > start
                    && Int32.TryParse(line.Substring(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out catalog)
                    && catalog >= 4 && catalog <= 6)
                {
                    return catalog;
                }
            }

            throw new GameDataException("아이도라 번역 " + lineNumber + "행의 catalog 값이 올바르지 않습니다(4~6).");
        }
    }
}
