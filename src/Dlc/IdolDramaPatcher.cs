using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ImasKoreanPatcher
{
    internal sealed class IdolDramaPatcher
    {
        private const int ScbSectionTable = 0x70;
        private const int ScbSectionCount = 7;
        private const int MsgCountOffset = 0x20;
        private const int MsgTableOffset = 0x30;
        private readonly Dictionary<string, string> translations;
        private readonly HangulRemapper remapper;

        public IdolDramaPatcher(Dictionary<string, string> translations, HangulRemapper remapper)
        {
            this.translations = translations;
            this.remapper = remapper;
        }

        public IdolDramaPatchResult PatchBna(byte[] bnaData)
        {
            BnaContainer archive = BnaContainer.Parse(bnaData);
            bool changed = false;
            int scbScanned = 0;
            int scbPatched = 0;
            int scanned = 0;
            int patched = 0;
            int missing = 0;

            for (int i = 0; i < archive.Entries.Count; i++)
            {
                BnaContainerEntry entry = archive.Entries[i];
                if (!entry.Path.EndsWith(".scb", StringComparison.OrdinalIgnoreCase)) continue;
                scbScanned++;
                ScbPatchResult result = PatchScb(entry.Data);
                scanned += result.Scanned;
                patched += result.Patched;
                missing += result.Missing;
                if (!result.Changed) continue;
                entry.Data = result.Data;
                scbPatched++;
                changed = true;
            }

            IdolDramaPatchResult finalResult = new IdolDramaPatchResult();
            finalResult.Data = changed ? archive.Rebuild() : bnaData;
            finalResult.Changed = changed;
            finalResult.ScbFilesScanned = scbScanned;
            finalResult.ScbFilesPatched = scbPatched;
            finalResult.MessagesScanned = scanned;
            finalResult.MessagesPatched = patched;
            finalResult.MissingTranslations = missing;
            return finalResult;
        }

        private ScbPatchResult PatchScb(byte[] original)
        {
            ScbPatchResult result = new ScbPatchResult();
            result.Data = original;
            if (original.Length < ScbSectionTable + ScbSectionCount * 16 || !StartsWithAscii(original, "SCB")) return result;
            List<ScbSection> sections = ParseScb(original);
            for (int i = 0; i < sections.Count; i++)
            {
                if (sections[i].Label != "MSG") continue;
                MsgPatchResult msg = PatchMsg(sections[i].Data);
                result.Scanned = msg.Scanned;
                result.Patched = msg.Patched;
                result.Missing = msg.Missing;
                if (msg.Changed)
                {
                    sections[i].Data = msg.Data;
                    result.Data = RebuildScb(original, sections);
                    result.Changed = true;
                }
                return result;
            }
            return result;
        }

        private MsgPatchResult PatchMsg(byte[] original)
        {
            MsgPatchResult result = new MsgPatchResult();
            result.Data = original;
            if (original.Length < MsgTableOffset || !StartsWithAscii(original, "MSG")) return result;
            int count = ReadU16(original, MsgCountOffset);
            int zeroPoint = Align(MsgTableOffset + count * 8, 0x10);
            if (zeroPoint > original.Length) throw new GameDataException("MSG 목록이 구역 끝을 넘어갑니다.");

            List<string> texts = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                int table = MsgTableOffset + i * 8;
                int size = checked((int)ReadU32(original, table));
                int relativeOffset = checked((int)ReadU32(original, table + 4));
                int start = checked(zeroPoint + relativeOffset);
                if (size < 2 || start < 0 || start + size > original.Length)
                    throw new GameDataException("MSG 항목 " + i + "이(가) 올바르지 않습니다.");

                string japanese = Encoding.BigEndianUnicode.GetString(original, start, size - 2);
                string id = "jp_" + Sha1Prefix(japanese);
                string korean;
                if (translations.TryGetValue(id, out korean))
                {
                    texts.Add(remapper.Apply(korean));
                    result.Patched++;
                }
                else
                {
                    texts.Add(japanese);
                    result.Missing++;
                }
            }
            result.Scanned = count;
            if (result.Patched > 0)
            {
                result.Data = BuildMsg(original, texts);
                result.Changed = true;
            }
            return result;
        }

        private static List<ScbSection> ParseScb(byte[] data)
        {
            List<ScbSection> sections = new List<ScbSection>();
            for (int i = 0; i < ScbSectionCount; i++)
            {
                int table = ScbSectionTable + i * 16;
                byte[] labelRaw = new byte[4];
                byte[] padding = new byte[4];
                Buffer.BlockCopy(data, table, labelRaw, 0, 4);
                Buffer.BlockCopy(data, table + 12, padding, 0, 4);
                int size = checked((int)ReadU32(data, table + 4));
                int offset = checked((int)ReadU32(data, table + 8));
                if (offset < 0 || size < 0 || offset + size > data.Length)
                    throw new GameDataException("SCB 구역이 파일 끝을 넘어갑니다.");
                byte[] sectionData = new byte[size];
                Buffer.BlockCopy(data, offset, sectionData, 0, size);
                ScbSection section = new ScbSection();
                section.Index = i;
                section.LabelRaw = labelRaw;
                section.Label = DecodeLabel(labelRaw);
                section.OriginalOffset = offset;
                section.Padding = padding;
                section.Data = sectionData;
                sections.Add(section);
            }
            return sections;
        }

        private static byte[] RebuildScb(byte[] original, List<ScbSection> sections)
        {
            List<ScbSection> ordered = new List<ScbSection>(sections);
            ordered.Sort(delegate(ScbSection left, ScbSection right)
            {
                return left.OriginalOffset.CompareTo(right.OriginalOffset);
            });

            MemoryStream stream = new MemoryStream();
            stream.Write(original, 0, ordered[0].OriginalOffset);
            bool postMsg = false;
            Dictionary<int, int> offsets = new Dictionary<int, int>();
            for (int i = 0; i < ordered.Count; i++)
            {
                ScbSection section = ordered[i];
                offsets[section.Index] = checked((int)stream.Position);
                stream.Write(section.Data, 0, section.Data.Length);
                Pad(stream, 0x10, postMsg ? (byte)0xCC : (byte)0xCD);
                if (section.Label == "MSG") postMsg = true;
            }
            Pad(stream, 0x10, 0xCC);
            byte[] output = stream.ToArray();
            stream.Dispose();
            WriteU32(output, 0x10, checked((uint)(output.Length - 0x20)));

            for (int i = 0; i < sections.Count; i++)
            {
                ScbSection section = sections[i];
                int table = ScbSectionTable + section.Index * 16;
                Buffer.BlockCopy(section.LabelRaw, 0, output, table, 4);
                WriteU32(output, table + 4, checked((uint)section.Data.Length));
                WriteU32(output, table + 8, checked((uint)offsets[section.Index]));
                Buffer.BlockCopy(section.Padding, 0, output, table + 12, 4);
            }
            return output;
        }

        private static byte[] BuildMsg(byte[] original, List<string> texts)
        {
            MemoryStream stream = new MemoryStream();
            stream.Write(original, 0, Math.Min(MsgTableOffset, original.Length));
            while (stream.Length < MsgTableOffset) stream.WriteByte(0);
            WriteU16At(stream, MsgCountOffset, checked((ushort)texts.Count));

            List<byte[]> payloads = new List<byte[]>();
            int dataSize = 0;
            for (int i = 0; i < texts.Count; i++)
            {
                byte[] encoded = Encoding.BigEndianUnicode.GetBytes(texts[i]);
                byte[] payload = new byte[encoded.Length + 2];
                Buffer.BlockCopy(encoded, 0, payload, 0, encoded.Length);
                payloads.Add(payload);
                dataSize = checked(dataSize + payload.Length);
            }
            int headerSize = checked(16 + texts.Count * 8 + (texts.Count % 2 == 1 ? 8 : 0));
            WriteU16At(stream, 0x26, checked((ushort)dataSize));
            WriteU16At(stream, 0x2A, checked((ushort)headerSize));

            int textOffset = 0;
            for (int i = 0; i < payloads.Count; i++)
            {
                WriteU32(stream, checked((uint)payloads[i].Length));
                WriteU32(stream, checked((uint)textOffset));
                textOffset += payloads[i].Length;
            }
            Pad(stream, 0x10, 0xCD);
            for (int i = 0; i < payloads.Count; i++) stream.Write(payloads[i], 0, payloads[i].Length);
            byte[] output = stream.ToArray();
            stream.Dispose();
            WriteU32(output, 0x10, checked((uint)(output.Length - 0x20)));
            return output;
        }

        private static bool StartsWithAscii(byte[] data, string text)
        {
            if (data.Length < text.Length) return false;
            for (int i = 0; i < text.Length; i++) if (data[i] != (byte)text[i]) return false;
            return true;
        }

        private static string DecodeLabel(byte[] data)
        {
            int length = 0;
            while (length < data.Length && data[length] != 0) length++;
            return Encoding.ASCII.GetString(data, 0, length);
        }

        private static string Sha1Prefix(string text)
        {
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder builder = new StringBuilder(16);
                for (int i = 0; i < 8; i++) builder.Append(hash[i].ToString("x2"));
                return builder.ToString();
            }
        }

        private static int Align(int value, int boundary)
        {
            int over = value % boundary;
            return over == 0 ? value : value + boundary - over;
        }

        private static int ReadU16(byte[] data, int offset) { return (data[offset] << 8) | data[offset + 1]; }
        private static uint ReadU32(byte[] data, int offset)
        {
            return ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16)
                | ((uint)data[offset + 2] << 8) | data[offset + 3];
        }

        private static void WriteU32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)(value >> 24);
            data[offset + 1] = (byte)(value >> 16);
            data[offset + 2] = (byte)(value >> 8);
            data[offset + 3] = (byte)value;
        }

        private static void WriteU32(Stream stream, uint value)
        {
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        private static void WriteU16At(MemoryStream stream, int offset, ushort value)
        {
            long position = stream.Position;
            stream.Position = offset;
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
            stream.Position = position;
        }

        private static void Pad(Stream stream, int boundary, byte value)
        {
            while (stream.Position % boundary != 0) stream.WriteByte(value);
        }

        private sealed class ScbSection
        {
            public int Index;
            public byte[] LabelRaw;
            public string Label;
            public int OriginalOffset;
            public byte[] Padding;
            public byte[] Data;
        }

        private sealed class ScbPatchResult
        {
            public ScbPatchResult() { Data = new byte[0]; }
            public byte[] Data;
            public bool Changed;
            public int Scanned;
            public int Patched;
            public int Missing;
        }

        private sealed class MsgPatchResult
        {
            public MsgPatchResult() { Data = new byte[0]; }
            public byte[] Data;
            public bool Changed;
            public int Scanned;
            public int Patched;
            public int Missing;
        }
    }
}
