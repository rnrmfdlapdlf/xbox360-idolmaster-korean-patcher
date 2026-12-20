using System;
using System.Collections.Generic;

namespace ImasKoreanPatcher
{
    // Moves kanji glyph records of font27.nfh to standard Unicode Hangul code points.
    //
    // For each table entry the record named by donor_record_index (a kanji that
    // no game text uses) gets the Hangul code point; FontPatchRunner draws the
    // Hangul glyph into that record's cell of font27.nut. The kanji code point
    // leaves the font, so the record count does not change.
    //
    // NFH layout used by the game's glyph lookup (0x82412340):
    //   0x08        glyph count
    //   0x50        256 x int32: for each high byte, (first record index - low byte of that record),
    //               or 0x80000001 when no record has that high byte
    //   0x450       32-byte records sorted by code point
    //   record 0x08 bearing X (1/64 px)
    //   record 0x0A bearing Y: glyph top above the baseline (1/64 px); the draw
    //               code (0x8212CBA8) places the glyph vertically with it
    //   record 0x0C advance (1/64 px)
    //   record 0x14 box width - 1, record 0x15 box height - 1 (texels read from x, y)
    //   record 0x16 code point (big endian)
    //   record 0x18 distance back to the first record with the same high byte
    //   record 0x19 distance forward to the last record with the same high byte
    internal static class NfhUnicodeGlyphBuilder
    {
        private const int CountOffset = 8;
        private const int HighByteTableOffset = 0x50;
        private const int RecordOffset = 0x450;
        private const int RecordSize = 32;
        private const int CodepointOffset = 0x16;
        private const int BlockBackOffset = 0x18;
        private const int BlockForwardOffset = 0x19;
        private const uint MissingHighByte = 0x80000001;
        private const int MetricsOffset = 0x08;

        // Every Hangul record gets the same metrics, so Hangul keeps one height and
        // one spacing whichever kanji cell holds its glyph. Values are the most
        // common ones among the font's kanji: bearing X 1 px, bearing Y 22 px
        // (FontPatchRunner draws the Hangul baseline 20 px below the cell top, as
        // the old donor glyphs were mostly shown), advance 27 px; 0x0E, 0x10 and
        // 0x12 hold the most common kanji values too.
        private static readonly short[] HangulMetrics = new short[] { 64, 1408, 1728, -474, 40, 1024 };

        public static byte[] MoveToHangul(byte[] nfhBytes, IEnumerable<HangulFontRemapEntry> entries, out int moved)
        {
            int count = (int)ReadU32(nfhBytes, CountOffset);
            if (nfhBytes.Length != RecordOffset + count * RecordSize)
            {
                throw new GameDataException("font27.nfh 크기가 예상한 구조와 다릅니다.");
            }

            List<byte[]> records = new List<byte[]>();
            HashSet<int> codepoints = new HashSet<int>();
            for (int index = 0; index < count; index++)
            {
                byte[] record = new byte[RecordSize];
                Buffer.BlockCopy(nfhBytes, RecordOffset + index * RecordSize, record, 0, RecordSize);
                records.Add(record);
                codepoints.Add(ReadCodepoint(record));
            }

            moved = 0;
            HashSet<int> usedRecords = new HashSet<int>();
            foreach (HangulFontRemapEntry entry in entries)
            {
                if (entry.DonorRecordIndex < 0 || entry.DonorRecordIndex >= count)
                {
                    throw new GameDataException("한글 글꼴 표의 기록 번호가 font27.nfh 범위를 벗어났습니다: " + entry.Hangul);
                }

                if (!usedRecords.Add(entry.DonorRecordIndex))
                {
                    throw new GameDataException("한글 글꼴 표에서 같은 기록을 두 글자가 씁니다: " + entry.Hangul);
                }

                byte[] record = records[entry.DonorRecordIndex];
                if (ReadCodepoint(record) != entry.Donor)
                {
                    throw new GameDataException("한글 글꼴 표의 한자와 font27.nfh 기록이 맞지 않습니다: " + entry.Hangul);
                }

                if (codepoints.Contains(entry.Hangul))
                {
                    throw new GameDataException("font27.nfh에 이미 있는 글자입니다: " + entry.Hangul);
                }

                codepoints.Remove(entry.Donor);
                codepoints.Add(entry.Hangul);
                WriteCodepoint(record, entry.Hangul);
                WriteHangulMetrics(record);
                moved++;
            }

            records.Sort(delegate(byte[] left, byte[] right)
            {
                return ReadCodepoint(left).CompareTo(ReadCodepoint(right));
            });

            WriteBlockDistances(records);

            byte[] output = new byte[nfhBytes.Length];
            Buffer.BlockCopy(nfhBytes, 0, output, 0, RecordOffset);
            WriteHighByteTable(output, records);
            for (int index = 0; index < records.Count; index++)
            {
                Buffer.BlockCopy(records[index], 0, output, RecordOffset + index * RecordSize, RecordSize);
            }

            return output;
        }

        private static void WriteBlockDistances(List<byte[]> records)
        {
            int blockStart = 0;
            while (blockStart < records.Count)
            {
                int highByte = ReadCodepoint(records[blockStart]) >> 8;
                int blockEnd = blockStart;
                while (blockEnd + 1 < records.Count && (ReadCodepoint(records[blockEnd + 1]) >> 8) == highByte)
                {
                    blockEnd++;
                }

                for (int index = blockStart; index <= blockEnd; index++)
                {
                    records[index][BlockBackOffset] = (byte)(index - blockStart);
                    records[index][BlockForwardOffset] = (byte)(blockEnd - index);
                }

                blockStart = blockEnd + 1;
            }
        }

        private static void WriteHighByteTable(byte[] output, List<byte[]> records)
        {
            for (int highByte = 0; highByte < 256; highByte++)
            {
                WriteU32(output, HighByteTableOffset + highByte * 4, MissingHighByte);
            }

            int previousHighByte = -1;
            for (int index = 0; index < records.Count; index++)
            {
                int codepoint = ReadCodepoint(records[index]);
                int highByte = codepoint >> 8;
                if (highByte != previousHighByte)
                {
                    int start = index - (codepoint & 0xFF);
                    WriteU32(output, HighByteTableOffset + highByte * 4, unchecked((uint)start));
                    previousHighByte = highByte;
                }
            }
        }

        private static void WriteHangulMetrics(byte[] record)
        {
            for (int index = 0; index < HangulMetrics.Length; index++)
            {
                ushort value = unchecked((ushort)HangulMetrics[index]);
                record[MetricsOffset + index * 2] = (byte)(value >> 8);
                record[MetricsOffset + index * 2 + 1] = (byte)value;
            }
        }

        private static int ReadCodepoint(byte[] record)
        {
            return (record[CodepointOffset] << 8) | record[CodepointOffset + 1];
        }

        private static void WriteCodepoint(byte[] record, char codepoint)
        {
            record[CodepointOffset] = (byte)(codepoint >> 8);
            record[CodepointOffset + 1] = (byte)codepoint;
        }

        private static uint ReadU32(byte[] data, int offset)
        {
            return (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);
        }

        private static void WriteU32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)(value >> 24);
            data[offset + 1] = (byte)(value >> 16);
            data[offset + 2] = (byte)(value >> 8);
            data[offset + 3] = (byte)value;
        }
    }
}
