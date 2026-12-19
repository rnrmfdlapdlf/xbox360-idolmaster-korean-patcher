using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ImasKoreanPatcher
{
    internal static class CatalogImagePatcher
    {
        public static CatalogImagePatchResult Patch(byte[] originalBna, string imageDirectory)
        {
            if (!Directory.Exists(imageDirectory))
                throw new GameDataException("카탈로그 이미지 폴더가 없습니다: " + imageDirectory);
            string[] imagePaths = Directory.GetFiles(imageDirectory, "*.png", SearchOption.TopDirectoryOnly);
            Array.Sort(imagePaths, StringComparer.OrdinalIgnoreCase);
            if (imagePaths.Length == 0)
                throw new GameDataException("카탈로그 이미지(PNG)가 없습니다: " + imageDirectory);

            byte[] output = (byte[])originalBna.Clone();
            Dictionary<string, BnaLocation> entries = ParseLocations(output);
            int patched = 0;
            for (int i = 0; i < imagePaths.Length; i++)
            {
                string imagePath = imagePaths[i];
                string nutName = Path.GetFileNameWithoutExtension(imagePath) + ".nut";
                BnaLocation location;
                if (!entries.TryGetValue(nutName, out location))
                    throw new GameDataException("BNA에서 이미지 항목을 찾을 수 없습니다: " + Path.GetFileName(imagePath) + " (" + nutName + ")");

                byte[] nutData = new byte[location.Size];
                Buffer.BlockCopy(output, location.Offset, nutData, 0, location.Size);
                NutTexture texture = NutTexture.Parse(nutData);
                NutTexturePage page = texture.GetPage(0);
                if (page == null) throw new GameDataException(nutName + ": 텍스처 페이지가 없습니다.");
                if (texture.GetPage(1) != null) throw new GameDataException(nutName + ": 텍스처 페이지가 하나여야 합니다.");

                byte[] rgba = LoadRgba(imagePath, page.Width, page.Height);
                Bc3Dxt3Codec.EncodeDxt3Rgba(texture.Data, page.DataOffset, page.Width, page.Height, rgba);
                Buffer.BlockCopy(texture.Data, 0, output, location.Offset, texture.Data.Length);
                patched++;
            }

            CatalogImagePatchResult result = new CatalogImagePatchResult();
            result.Data = output;
            result.PatchedCount = patched;
            return result;
        }

        private static byte[] LoadRgba(string path, int expectedWidth, int expectedHeight)
        {
            using (Bitmap source = new Bitmap(path))
            {
                if (source.Width != expectedWidth || source.Height != expectedHeight)
                    throw new GameDataException(String.Format("{0}: 크기가 {1}x{2}이어야 하는데 {3}x{4}입니다.",
                        Path.GetFileName(path), expectedWidth, expectedHeight, source.Width, source.Height));

                using (Bitmap bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        graphics.DrawImageUnscaled(source, 0, 0);
                    }

                    Rectangle rectangle = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
                    BitmapData bits = bitmap.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        int stride = Math.Abs(bits.Stride);
                        byte[] bgra = new byte[stride * bitmap.Height];
                        Marshal.Copy(bits.Scan0, bgra, 0, bgra.Length);
                        byte[] rgba = new byte[checked(bitmap.Width * bitmap.Height * 4)];
                        for (int y = 0; y < bitmap.Height; y++)
                        {
                            int sourceRow = bits.Stride >= 0 ? y * stride : (bitmap.Height - 1 - y) * stride;
                            int destinationRow = y * bitmap.Width * 4;
                            for (int x = 0; x < bitmap.Width; x++)
                            {
                                int sourceOffset = sourceRow + x * 4;
                                int destinationOffset = destinationRow + x * 4;
                                rgba[destinationOffset] = bgra[sourceOffset + 2];
                                rgba[destinationOffset + 1] = bgra[sourceOffset + 1];
                                rgba[destinationOffset + 2] = bgra[sourceOffset];
                                rgba[destinationOffset + 3] = bgra[sourceOffset + 3];
                            }
                        }
                        return rgba;
                    }
                    finally
                    {
                        bitmap.UnlockBits(bits);
                    }
                }
            }
        }

        private static Dictionary<string, BnaLocation> ParseLocations(byte[] data)
        {
            if (data.Length < 8 || Encoding.ASCII.GetString(data, 0, 4) != "BNA0")
                throw new GameDataException("BNA 파일 형식이 아닙니다(BNA0 표시 없음).");
            int count = checked((int)ReadUInt32BigEndian(data, 4));
            if (8 + count * 16 > data.Length) throw new GameDataException("BNA 목록이 파일 끝을 넘어갑니다.");

            Dictionary<string, BnaLocation> entries = new Dictionary<string, BnaLocation>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                int row = 8 + i * 16;
                string fileName = ReadCString(data, checked((int)ReadUInt32BigEndian(data, row + 4)));
                int offset = checked((int)ReadUInt32BigEndian(data, row + 8));
                int size = checked((int)ReadUInt32BigEndian(data, row + 12));
                if (offset < 0 || size < 0 || offset + size > data.Length)
                    throw new GameDataException("BNA 항목 " + i + "이(가) 파일 끝을 넘어갑니다.");
                if (entries.ContainsKey(fileName)) throw new GameDataException("BNA에 같은 파일 이름이 둘 이상 있습니다: " + fileName);
                entries.Add(fileName, new BnaLocation(offset, size));
            }
            return entries;
        }

        private static string ReadCString(byte[] data, int offset)
        {
            if (offset < 0 || offset >= data.Length) throw new GameDataException("BNA 이름 위치가 올바르지 않습니다.");
            int end = offset;
            while (end < data.Length && data[end] != 0) end++;
            return Encoding.UTF8.GetString(data, offset, end - offset);
        }

        private static uint ReadUInt32BigEndian(byte[] data, int offset)
        {
            return ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16)
                | ((uint)data[offset + 2] << 8) | data[offset + 3];
        }

        private sealed class BnaLocation
        {
            public BnaLocation(int offset, int size) { Offset = offset; Size = size; }
            public int Offset;
            public int Size;
        }
    }
}
