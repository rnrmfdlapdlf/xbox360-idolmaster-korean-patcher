using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ImasKoreanPatcher
{
    // GOD(Games on Demand)의 Data0000, Data0001... 파일에서 해시 블록을 걷어내고
    // 원래 게임 이미지(XISO)를 하나의 파일로 다시 이어 붙인다.
    //
    // Data 파일 하나의 구조 (iso2god와 같은 구조):
    //   [마스터 해시 블록 4KB]
    //   ( [서브 해시 블록 4KB] [게임 데이터 최대 204블록 x 4KB] ) x 최대 203번
    internal static class GodImageReader
    {
        private const int BlockSize = 0x1000;
        private const int BlocksPerSubpart = 0xCC;
        private const int SubpartDataSize = BlockSize * BlocksPerSubpart;
        private const long VolumeDescriptorOffset = 0x10000;
        private const string VolumeMagic = "MICROSOFT*XBOX*MEDIA";

        public static IList<string> FindDataFiles(string dataDirectory)
        {
            List<string> parts = new List<string>();
            for (int index = 0; index < 10000; index++)
            {
                string partPath = Path.Combine(dataDirectory, "Data" + index.ToString("D4"));
                if (!File.Exists(partPath))
                {
                    break;
                }
                parts.Add(partPath);
            }
            return parts;
        }

        public static void WriteIso(string dataDirectory, string outputIsoPath, Action<int, int> partProgress)
        {
            IList<string> parts = FindDataFiles(dataDirectory);
            if (parts.Count == 0)
            {
                throw new FileNotFoundException("GOD 데이터 파일(Data0000)을 찾을 수 없습니다.", Path.Combine(dataDirectory, "Data0000"));
            }

            byte[] buffer = new byte[SubpartDataSize];
            using (FileStream output = new FileStream(outputIsoPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
            {
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    using (FileStream input = new FileStream(parts[partIndex], FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
                    {
                        // 마스터 해시 블록은 건너뛴다.
                        input.Seek(BlockSize, SeekOrigin.Begin);

                        // 서브 해시 블록 다음에 게임 데이터가 이어지는 묶음을 끝까지 반복한다.
                        while (input.Length - input.Position > BlockSize)
                        {
                            input.Seek(BlockSize, SeekOrigin.Current);
                            int dataLength = (int)Math.Min(SubpartDataSize, input.Length - input.Position);
                            ReadExactly(input, buffer, dataLength);
                            output.Write(buffer, 0, dataLength);
                        }
                    }

                    if (partProgress != null)
                    {
                        partProgress(partIndex + 1, parts.Count);
                    }
                }
            }

            if (!HasXboxVolume(outputIsoPath))
            {
                throw new InvalidOperationException("GOD 데이터에서 게임 이미지를 찾을 수 없습니다. 지원하지 않는 GOD 형식입니다.");
            }
        }

        private static bool HasXboxVolume(string isoPath)
        {
            using (FileStream stream = File.OpenRead(isoPath))
            {
                if (stream.Length < VolumeDescriptorOffset + VolumeMagic.Length)
                {
                    return false;
                }

                byte[] magic = new byte[VolumeMagic.Length];
                stream.Seek(VolumeDescriptorOffset, SeekOrigin.Begin);
                ReadExactly(stream, magic, magic.Length);
                return Encoding.ASCII.GetString(magic) == VolumeMagic;
            }
        }

        private static void ReadExactly(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0)
                {
                    throw new EndOfStreamException("GOD 데이터 파일이 예상보다 짧습니다.");
                }
                offset += read;
            }
        }
    }
}
