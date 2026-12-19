using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ImasKoreanPatcher
{
    // Xbox 360 STFS 패키지(DLC)를 열어 파일을 읽고, 같은 블록 안에서 바꿔 쓴다.
    //
    // 구조 요약 (해시 표 사본이 1개인 LIVE/PIRS 패키지만 다룬다)
    // - 헤더 뒤로 4 KiB 블록이 이어진다. 데이터 블록 170개마다 그 해시를 담은 0단계 해시 표가 1개 있다.
    // - 0단계 해시 표 170개(데이터 28,900블록)마다 1단계 해시 표가 1개 있다. 그 위로 2단계도 있다.
    // - 가장 위 단계 해시 표의 SHA-1은 헤더 0x381에, 헤더(0x344~헤더 끝)의 SHA-1은 0x32C에 있다.
    // 파일을 바꾸면 바뀐 블록부터 위로 해시를 다시 계산해 UpdateHashes()로 적어 넣어야 한다.
    // 패키지 서명(0x004~)은 다시 만들 수 없으므로 그대로 둔다.
    internal sealed class StfsPackage : IDisposable
    {
        private const int BlockSize = 0x1000;
        private const int HashEntrySize = 24;
        private const int HashesPerTable = 170;
        private const int Level1Span = HashesPerTable * HashesPerTable;   // 28,900
        private const int Level2Span = Level1Span * HashesPerTable;       // 4,913,000

        private const int HeaderHashOffset = 0x32C;
        private const int HeaderHashedStart = 0x344;
        private const int RootHashOffset = 0x381;

        private readonly FileStream stream;
        private readonly long headerEnd;
        private readonly int totalBlocks;
        private readonly int rootLevel;
        private readonly int fileTableBlockCount;
        private readonly int fileTableStartBlock;
        private readonly List<StfsEntry> entries;
        private readonly HashSet<int> changedBlocks = new HashSet<int>();

        public StfsPackage(string path, uint expectedTitleId)
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            try
            {
                if (stream.Length < 0x400)
                {
                    throw new GameDataException("DLC 패키지 헤더가 잘렸습니다.");
                }

                byte[] header = ReadAt(0, 0x400);
                string magic = Encoding.ASCII.GetString(header, 0, 4);
                if (magic != "LIVE" && magic != "PIRS")
                {
                    throw new GameDataException("지원하지 않는 DLC 패키지 형식입니다: " + magic.Trim());
                }

                if (ReadUInt32BigEndian(header, 0x360) != expectedTitleId)
                {
                    throw new GameDataException("아이돌마스터용 DLC 패키지가 아닙니다.");
                }

                if (header[0x379] != 0x24)
                {
                    throw new GameDataException("STFS 볼륨 정보 크기가 올바르지 않습니다.");
                }

                // 0x37B의 0번 비트가 1이면 해시 표 사본이 1개다. 아이마스 DLC 12개는 모두 이 형식이다.
                if ((header[0x37B] & 1) == 0)
                {
                    throw new GameDataException("해시 표 사본이 2개인 DLC 패키지는 지원하지 않습니다.");
                }

                uint headerSize = ReadUInt32BigEndian(header, 0x340);
                headerEnd = (headerSize + BlockSize - 1) & ~(long)(BlockSize - 1);
                if (headerSize < 0x400 || headerEnd > stream.Length)
                {
                    throw new GameDataException("DLC 패키지 헤더 크기가 올바르지 않습니다.");
                }

                totalBlocks = checked((int)ReadUInt32BigEndian(header, 0x395));
                if (totalBlocks <= 0 || totalBlocks > Level2Span)
                {
                    throw new GameDataException("DLC 패키지 블록 수가 올바르지 않습니다.");
                }

                rootLevel = totalBlocks > Level1Span ? 2 : (totalBlocks > HashesPerTable ? 1 : 0);
                fileTableBlockCount = ReadUInt16LittleEndian(header, 0x37C);
                fileTableStartBlock = ReadUInt24LittleEndian(header, 0x37E);

                if (!HashEquals(Sha1(ReadAt(HeaderHashedStart, (int)(headerEnd - HeaderHashedStart))), header, HeaderHashOffset))
                {
                    throw new GameDataException("DLC 패키지 헤더 해시가 맞지 않습니다. 원본 파일이 손상되었을 수 있습니다.");
                }

                entries = ReadFileTable();
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public List<StfsEntry> Entries
        {
            get { return entries; }
        }

        public StfsEntry GetFile(string name)
        {
            StfsEntry match = null;
            foreach (StfsEntry entry in entries)
            {
                if (entry.IsDirectory || !String.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (match != null)
                {
                    throw new GameDataException("DLC 패키지에 같은 이름의 파일이 둘 이상 있습니다: " + name);
                }

                match = entry;
            }

            if (match == null)
            {
                throw new GameDataException("DLC 패키지에서 파일을 찾을 수 없습니다: " + name);
            }

            return match;
        }

        public byte[] ReadEntry(StfsEntry entry)
        {
            int requiredBlocks = CheckEntryBlocks(entry, entry.Size);
            byte[] output = new byte[entry.Size];
            for (int i = 0; i < requiredBlocks; i++)
            {
                byte[] block = ReadDataBlock(entry.StartBlock + i);
                int offset = i * BlockSize;
                Buffer.BlockCopy(block, 0, output, offset, Math.Min(BlockSize, output.Length - offset));
            }

            return output;
        }

        // 파일 내용을 바꾼다. 원래 배정된 블록 수 안에 들어가야 한다.
        public void ReplaceEntry(StfsEntry entry, byte[] data)
        {
            int requiredBlocks = CheckEntryBlocks(entry, data.Length);
            for (int i = 0; i < requiredBlocks; i++)
            {
                byte[] block = new byte[BlockSize];
                int offset = i * BlockSize;
                Buffer.BlockCopy(data, offset, block, 0, Math.Min(BlockSize, data.Length - offset));
                WriteDataBlock(entry.StartBlock + i, block);
            }

            // 파일 목록 블록의 크기 칸(빅엔디언 4바이트)을 고친다. 이 블록도 해시를 다시 계산해야 한다.
            byte[] table = ReadDataBlock(entry.TableLogicalBlock);
            WriteUInt32BigEndian(table, entry.TableSlot * 0x40 + 0x34, checked((uint)data.Length));
            WriteDataBlock(entry.TableLogicalBlock, table);
            entry.Size = data.Length;
        }

        // 바뀐 데이터 블록부터 0단계, 1단계, 2단계 해시 표, 헤더의 최상위 해시, 헤더 해시 순으로 다시 쓴다.
        public void UpdateHashes()
        {
            if (changedBlocks.Count == 0)
            {
                return;
            }

            for (int level = 0; level <= rootLevel; level++)
            {
                int childSpan = ChildSpan(level);
                Dictionary<int, byte[]> tables = new Dictionary<int, byte[]>();
                foreach (int block in changedBlocks)
                {
                    int tablePhysical = HashTablePhysicalBlock(block, level);
                    byte[] table;
                    if (!tables.TryGetValue(tablePhysical, out table))
                    {
                        table = ReadPhysicalBlock(tablePhysical);
                        tables.Add(tablePhysical, table);
                    }

                    byte[] childHash = level == 0
                        ? Sha1(ReadDataBlock(block))
                        : Sha1(ReadPhysicalBlock(HashTablePhysicalBlock(block, level - 1)));
                    int entryOffset = ((block / childSpan) % HashesPerTable) * HashEntrySize;
                    Buffer.BlockCopy(childHash, 0, table, entryOffset, childHash.Length);
                }

                foreach (KeyValuePair<int, byte[]> pair in tables)
                {
                    WritePhysicalBlock(pair.Key, pair.Value);
                }
            }

            byte[] rootHash = Sha1(ReadPhysicalBlock(HashTablePhysicalBlock(0, rootLevel)));
            WriteAt(RootHashOffset, rootHash);
            byte[] headerHash = Sha1(ReadAt(HeaderHashedStart, (int)(headerEnd - HeaderHashedStart)));
            WriteAt(HeaderHashOffset, headerHash);
            stream.Flush(true);
        }

        // 바뀐 블록이 속한 해시 경로와 헤더 해시를 처음부터 다시 계산해 맞는지 확인한다.
        public void VerifyHashes()
        {
            byte[] header = ReadAt(0, 0x400);
            if (!HashEquals(Sha1(ReadAt(HeaderHashedStart, (int)(headerEnd - HeaderHashedStart))), header, HeaderHashOffset))
            {
                throw new GameDataException("패치한 DLC 패키지의 헤더 해시 검증에 실패했습니다.");
            }

            if (!HashEquals(Sha1(ReadPhysicalBlock(HashTablePhysicalBlock(0, rootLevel))), header, RootHashOffset))
            {
                throw new GameDataException("패치한 DLC 패키지의 최상위 해시 검증에 실패했습니다.");
            }

            foreach (int block in changedBlocks)
            {
                for (int level = 0; level <= rootLevel; level++)
                {
                    byte[] table = ReadPhysicalBlock(HashTablePhysicalBlock(block, level));
                    byte[] childHash = level == 0
                        ? Sha1(ReadDataBlock(block))
                        : Sha1(ReadPhysicalBlock(HashTablePhysicalBlock(block, level - 1)));
                    int entryOffset = ((block / ChildSpan(level)) % HashesPerTable) * HashEntrySize;
                    if (!HashEquals(childHash, table, entryOffset))
                    {
                        throw new GameDataException("패치한 DLC 패키지의 블록 해시 검증에 실패했습니다.");
                    }
                }
            }
        }

        public void Dispose()
        {
            stream.Dispose();
        }

        private int CheckEntryBlocks(StfsEntry entry, int size)
        {
            if (entry.IsDirectory)
            {
                throw new GameDataException("DLC 패키지의 폴더는 파일로 읽거나 쓸 수 없습니다: " + entry.Name);
            }

            int requiredBlocks = (size + BlockSize - 1) / BlockSize;
            if (requiredBlocks > entry.AllocatedBlocks)
            {
                throw new GameDataException(String.Format(
                    "{0}: 패치한 데이터에 {1}블록이 필요하지만 {2}블록만 배정되어 있습니다.",
                    entry.Name, requiredBlocks, entry.AllocatedBlocks));
            }

            if (requiredBlocks > 1 && !entry.IsConsecutive)
            {
                throw new GameDataException("연속되지 않은 블록에 저장된 DLC 파일은 지원하지 않습니다: " + entry.Name);
            }

            return requiredBlocks;
        }

        private List<StfsEntry> ReadFileTable()
        {
            List<StfsEntry> rows = new List<StfsEntry>();
            for (int tableIndex = 0; tableIndex < fileTableBlockCount; tableIndex++)
            {
                int logicalBlock = checked(fileTableStartBlock + tableIndex);
                byte[] block = ReadDataBlock(logicalBlock);
                for (int slot = 0; slot < 64; slot++)
                {
                    int offset = slot * 0x40;
                    int lengthFlags = block[offset + 0x28];
                    int nameLength = lengthFlags & 0x3F;
                    if (nameLength <= 0 || nameLength > 0x28)
                    {
                        continue;
                    }

                    StfsEntry entry = new StfsEntry();
                    entry.Name = Encoding.ASCII.GetString(block, offset, nameLength);
                    entry.IsDirectory = (lengthFlags & 0x80) != 0;
                    entry.IsConsecutive = (lengthFlags & 0x40) != 0;
                    entry.AllocatedBlocks = ReadUInt24LittleEndian(block, offset + 0x29);
                    entry.StartBlock = ReadUInt24LittleEndian(block, offset + 0x2F);
                    entry.Size = checked((int)ReadUInt32BigEndian(block, offset + 0x34));
                    entry.TableLogicalBlock = logicalBlock;
                    entry.TableSlot = slot;
                    rows.Add(entry);
                }
            }

            return rows;
        }

        private static int ChildSpan(int level)
        {
            if (level == 0)
            {
                return 1;
            }

            return level == 1 ? HashesPerTable : Level1Span;
        }

        // 데이터 블록 번호(논리) → 헤더 뒤 실제 블록 번호. 앞에 놓인 해시 표 수만큼 밀린다.
        private static long DataPhysicalBlock(int logicalBlock)
        {
            long physical = logicalBlock + (logicalBlock + HashesPerTable) / HashesPerTable;
            if (logicalBlock >= HashesPerTable)
            {
                physical += (logicalBlock + Level1Span) / Level1Span;
                if (logicalBlock >= Level1Span)
                {
                    physical += (logicalBlock + Level2Span) / Level2Span;
                }
            }

            return physical;
        }

        // 데이터 블록이 속한 해시 표(0·1·2단계)의 실제 블록 번호.
        private static int HashTablePhysicalBlock(int logicalBlock, int level)
        {
            if (level == 2)
            {
                return Level1Span + HashesPerTable + 1;   // 29,071
            }

            if (level == 1)
            {
                return logicalBlock < Level1Span
                    ? HashesPerTable + 1
                    : (logicalBlock / Level1Span) * (Level1Span + HashesPerTable + 1) + 1;
            }

            if (logicalBlock < HashesPerTable)
            {
                return 0;
            }

            return (logicalBlock / HashesPerTable) * (HashesPerTable + 1)
                + (logicalBlock / Level1Span) + 1
                + (logicalBlock >= Level1Span ? 1 : 0);
        }

        private byte[] ReadDataBlock(int logicalBlock)
        {
            if (logicalBlock < 0 || logicalBlock >= totalBlocks)
            {
                throw new GameDataException("DLC 패키지 블록 번호가 범위를 벗어났습니다.");
            }

            return ReadPhysicalBlock(DataPhysicalBlock(logicalBlock));
        }

        private void WriteDataBlock(int logicalBlock, byte[] data)
        {
            if (logicalBlock < 0 || logicalBlock >= totalBlocks)
            {
                throw new GameDataException("DLC 패키지 블록 번호가 범위를 벗어났습니다.");
            }

            WritePhysicalBlock(DataPhysicalBlock(logicalBlock), data);
            changedBlocks.Add(logicalBlock);
        }

        private byte[] ReadPhysicalBlock(long physicalBlock)
        {
            return ReadAt(headerEnd + physicalBlock * BlockSize, BlockSize);
        }

        private void WritePhysicalBlock(long physicalBlock, byte[] data)
        {
            if (data.Length != BlockSize)
            {
                throw new ArgumentException("블록은 4 KiB 단위로만 쓸 수 있습니다.", "data");
            }

            WriteAt(headerEnd + physicalBlock * BlockSize, data);
        }

        private byte[] ReadAt(long offset, int count)
        {
            if (offset < 0 || offset + count > stream.Length)
            {
                throw new GameDataException("DLC 패키지 데이터가 잘렸습니다.");
            }

            byte[] buffer = new byte[count];
            stream.Position = offset;
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buffer, read, count - read);
                if (n == 0)
                {
                    throw new GameDataException("DLC 패키지 데이터가 잘렸습니다.");
                }

                read += n;
            }

            return buffer;
        }

        private void WriteAt(long offset, byte[] data)
        {
            stream.Position = offset;
            stream.Write(data, 0, data.Length);
        }

        private static byte[] Sha1(byte[] data)
        {
            using (SHA1 sha1 = SHA1.Create())
            {
                return sha1.ComputeHash(data);
            }
        }

        private static bool HashEquals(byte[] hash, byte[] data, int offset)
        {
            for (int i = 0; i < hash.Length; i++)
            {
                if (data[offset + i] != hash[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static int ReadUInt16LittleEndian(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8);
        }

        private static int ReadUInt24LittleEndian(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
        }

        private static uint ReadUInt32BigEndian(byte[] data, int offset)
        {
            return ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16)
                | ((uint)data[offset + 2] << 8) | data[offset + 3];
        }

        private static void WriteUInt32BigEndian(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)(value >> 24);
            data[offset + 1] = (byte)(value >> 16);
            data[offset + 2] = (byte)(value >> 8);
            data[offset + 3] = (byte)value;
        }
    }

    internal sealed class StfsEntry
    {
        public StfsEntry()
        {
            Name = String.Empty;
        }

        public string Name { get; set; }
        public bool IsDirectory { get; set; }
        public bool IsConsecutive { get; set; }
        public int AllocatedBlocks { get; set; }
        public int StartBlock { get; set; }
        public int Size { get; set; }
        public int TableLogicalBlock { get; set; }
        public int TableSlot { get; set; }
    }
}
